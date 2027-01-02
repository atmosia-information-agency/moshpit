"""Measure what a player can see and walk on, using only a floor raster."""

import json
from pathlib import Path
import sys

import numpy as np
from numba import njit
from scipy import ndimage as ndi


# Same spacing on both axes. Coordinates are in world tiles, with north up.
CENTERS = range(-112, 113, 56)
SCALES = (28, 56)
STEPS = 48


@njit(cache=True)
def walks(floor, row, col):
    """Nine cardinal BFS runs. The surrounding raster includes their entire search disks."""
    side = 2 * STEPS + 3
    distance = np.empty((side, side), np.int16)
    exits = np.empty((side, side), np.uint8)
    queue = np.empty((side * side, 2), np.int32)
    result = np.zeros((9, 6))
    n = 0
    for y in range(row - 16, row + 17, 16):
        for x in range(col - 16, col + 17, 16):
            # Snap to nearest floor. Ties resolve in raster order.
            best = 100000
            sy, sx = y, x
            for i in range(y - 8, y + 9):
                for j in range(x - 8, x + 9):
                    cost = (i - y) ** 2 + (j - x) ** 2
                    if floor[i, j] and cost < best:
                        best, sy, sx = cost, i, j
            assert best < 100000
            assert min(sy, sx, len(floor) - 1 - sy, len(floor) - 1 - sx) >= STEPS
            distance.fill(-1)
            center = STEPS + 1
            distance[center, center] = 0
            exits[center, center] = 0
            queue[0] = (center, center)
            head, tail = 0, 1
            near, far, multiple, extra, passages = 0, 0, 0, 0, 0
            while head < tail:
                i, j = queue[head]
                head += 1
                d = distance[i, j]
                direct = abs(i - center) + abs(j - center)
                if d <= 16:
                    near += 1
                if d >= STEPS // 2:
                    far += 1
                    # The mask records every first step on an equally short path.
                    mask = exits[i, j]
                    multiple += int((mask & (mask - 1)) != 0)
                    extra += (d - direct) / d
                    passages += int(floor[sy + i - center, sx + j - center] == 1)
                if d == STEPS:
                    continue
                for k, (di, dj) in enumerate(((0, 1), (1, 0), (0, -1), (-1, 0))):
                    a, b = i + di, j + dj
                    if not floor[sy + a - center, sx + b - center]:
                        continue
                    if distance[a, b] == -1:
                        distance[a, b] = d + 1
                        exits[a, b] = 0
                        queue[tail] = (a, b)
                        tail += 1
                    if distance[a, b] == d + 1:
                        exits[a, b] |= (1 << k) if not d else exits[i, j]
            # Directly nearby floor that requires more than the search budget.
            close, missed = 0, 0
            for i in range(-24, 25):
                for j in range(-24 + abs(i), 25 - abs(i)):
                    if floor[sy + i, sx + j]:
                        close += 1
                        missed += int(distance[center + i, center + j] < 0)
            result[n, 0] = near
            result[n, 1] = tail
            result[n, 2] = extra / max(1, far)
            result[n, 3] = multiple / max(1, far)
            result[n, 4] = missed / close
            result[n, 5] = passages / max(1, far)
            n += 1
    return result


def runs(mask):
    # Length of the uninterrupted run containing each tile, in one direction.
    x = np.arange(mask.shape[1])
    left = np.maximum.accumulate(np.where(mask, -1, x), axis=1)
    right = np.minimum.accumulate(np.where(mask, len(x), x)[:, ::-1], axis=1)[:, ::-1]
    return np.maximum(0, right - left - 1)


def layers(floor):
    walk = floor > 0
    x, y = runs(walk), runs(walk.T).T
    # Connected colors are observed regions. No access to original room IDs,
    # style, generation settings, positions, seeds or the number of proposals.
    regions = np.zeros_like(floor, dtype=np.int32)
    count = 0
    for color in np.unique(floor):
        if color < 2:
            continue
        ids, n = ndi.label(floor == color)
        regions[ids > 0] = ids[ids > 0] + count
        count += n
    return regions, np.maximum(x, y), np.minimum(x, y), ndi.distance_transform_cdt(walk, metric="chessboard")


def shape(patch, regions, length, width, clearance):
    walk = patch > 0
    hall = patch == 1
    dept = patch > 1
    # Label contiguous wall segments, excluding segments cut by the boundary.
    walls, _ = ndi.label(~walk, np.ones((3, 3)))
    boundary = np.unique(np.concatenate((walls[0], walls[-1], walls[:, 0], walls[:, -1])))
    islands = np.bincount(walls.ravel())
    islands[boundary] = islands[0] = 0
    # Splitting at one-tile bottlenecks gives the scale of open interiors.
    core, n = ndi.label(clearance > 1)
    sizes = np.bincount(core.ravel())[1:]
    areas = np.unique(regions[dept], return_counts=True)[1]
    colors = np.bincount(patch[dept])
    shares = colors[colors > 0] / max(1, dept.sum())
    a, b = length[walk], width[walk]
    return {
        "Surface": {
            "Wall fraction": 1 - walk.mean(),
            "Broad floor fraction": (clearance > 1).sum() / walk.sum(),
            "Clearance, 90th percentile": np.percentile(clearance[walk], 90),
            "Open interiors": n,
            "Largest interior share": sizes.max(initial=0) / walk.sum(),
            "Enclosed wall groups": np.count_nonzero(islands),
            "Isolated wall fraction": islands.sum() / patch.size,
        },
        "Sightlines": {
            "Median long axis": np.median(a),
            "Median short axis": np.median(b),
            "Long axis, 90th percentile": np.percentile(a, 90),
            "Mean axis contrast": np.mean((a - b) / (a + b)),
            "Passage run, floor weighted": length[hall].sum() / walk.sum(),
            "Department run, floor weighted": length[dept].sum() / walk.sum(),
        },
        "Composition": {
            "Passage share": hall.sum() / walk.sum(),
            "Department areas": len(areas),
            "Largest department share": areas.max(initial=0) / walk.sum(),
            "Department diversity": -np.sum(shares * np.log(shares)),
            "Dominant theme share": shares.max(initial=0),
            "Department area, median": np.median(areas) if len(areas) else 0,
        },
    }


def describe(floor, views, x, y):
    row, col = len(floor) // 2 - y, len(floor) // 2 + x
    features = {}
    for r in SCALES:
        patch = np.s_[row - r : row + r + 1, col - r : col + r + 1]
        for group, values in shape(floor[patch], *(v[patch] for v in views)).items():
            for key, value in values.items():
                features[group, key, r * 2 + 1] = value
    paths = walks(floor, row, col)
    for i, label in enumerate(
        (
            "Reach at 16",
            "Reach at 48",
            "Detour share",
            "Tied first steps",
            "Nearby but beyond 48",
            "Distant passage share",
        )
    ):
        features["Travel", label, 0] = paths[:, i].mean()
    features["Travel", "Reach variation", 0] = paths[:, 1].std()
    return features


def main(root):
    meta = json.loads((root / "index.json").read_text())
    dim = 2 * meta["half"] + 1
    rows, data = [], []
    for mode in ("old", "new", "legacy"):
        for seed in meta["seeds"] if mode != "legacy" else [42]:
            floor = np.fromfile(root / f"{mode}-{seed}.bin", dtype=np.uint8).reshape(dim, dim)
            views = layers(floor)
            points = [(x, y) for y in CENTERS for x in CENTERS]
            if mode == "legacy":
                points = [(90, -30), (-40, 50)]
            elif seed == 42:
                points.append((10, -107))
            for x, y in points:
                values = describe(floor, views, x, y)
                rows.append([mode, seed, x, y])
                data.append(list(values.values()))
    # Separate diagnostic crop for the reported cut-open frontage, outside the survey grid.
    edge = np.fromfile(root / "edge-42.bin", dtype=np.uint8).reshape(193, 193)
    rows.append(["edge", 42, -107, -303])
    data.append(list(describe(edge, layers(edge), 0, 0).values()))
    assert np.isfinite(data).all()
    np.savez(root / "features.npz", rows=rows, fields=list(values), data=data)
    print(len(data), "neighborhoods,", len(values), "measurements each")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
