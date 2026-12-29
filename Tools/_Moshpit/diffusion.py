"""Procedural diffusion of a latent deck field, with a rectilinear decoder."""

import numpy as np


def _denoise(rng, height, width):
    # Channels: circulation, hull mass, and two room signatures.
    z = rng.normal(size=(height, width, 4))
    for t in range(32, 0, -1):
        p = np.pad(z, ((1, 1), (1, 1), (0, 0)), mode='edge')
        mean = (p[1:-1, :-2] + p[1:-1, 2:] + p[:-2, 1:-1] + p[2:, 1:-1]) / 4
        # Start with heat flow and promote stable +/- domains as the noise cools.
        z = .35 * z + .65 * mean
        z += .13 * (t / 32)**2 * rng.normal(size=z.shape)
        z -= z.mean(axis=(0, 1))
        z /= z.std(axis=(0, 1)) + 1e-8
        z = np.tanh((.65 + .7 * (1 - t / 32)) * z)
    return z


def _sizes(length, count, profile):
    # One shared wall per seam. Grow wider bays at peaks of the profile.
    sizes = [3] * count
    weights = [chunk.mean() for chunk in np.array_split(profile, count)]
    for _ in range(length - 4 * count + 1):
        i = max(range(count), key=lambda j: weights[j] - .65 * sizes[j])
        sizes[i] += 1
    return sizes


def _bank(z, floor, bays, y, step):
    """Lay out bays from the spine outwards. Coordinates use half-open bounds."""
    h, w, _ = z.shape
    depth = h - 2 - y if step == 1 else y - 1
    bank = z[y:y + depth * step:step, 2:-2]
    rows = (depth + 1) // 4
    cols = max(2, round((w - 4) / 5))
    branches = min(rows - 1, cols // 3)
    while 4 * cols - 1 + 2 * branches > w - 4:
        cols -= 1
        branches = min(branches, cols // 3)
    widths = _sizes(w - 4 - 2 * branches, cols, bank[:, :, 1].mean(axis=0))
    heights = _sizes(depth, rows, bank[:, :, 1].mean(axis=1))

    # Snap the strongest circulation ridges in successive sectors to seams.
    aisles = set()
    for sector in np.array_split(np.arange(1, cols), branches) if branches else []:
        def strength(i):
            x = sum(widths[:i]) + i + 2 * len(aisles)
            return bank[:, x, 0].mean() - (.5 if i - 1 in aisles else 0)
        aisles.add(max(sector, key=strength))

    x = 2
    corridors = []
    for col, width in enumerate(widths):
        if col in aisles:
            corridors.append(x)
            x += 2
        start = y
        for row, length in enumerate(heights):
            end = start + step * (length - 1)
            top, bottom = sorted((start, end))
            mass = z[top:bottom + 1, x:x + width, 1].mean()
            outer = row == rows - 1
            corner = col in (0, cols - 1)
            # Peel away light outer bays, never the first row or an entire stack.
            if outer and rows > 1 and mass < (-.45 if corner else -.85):
                break
            if outer and length > 3 and mass < -.15:
                end -= step
            elif outer and mass > .38:
                end += step
            top, bottom = sorted((start, end))
            bays.append((x, top, x + width, bottom + 1))
            start = end + 2 * step
        x += width + 1

    # Stop an aisle when both flanking stacks have ended.
    for x in corridors:
        neighbors = [b for b in bays if (b[0] == x + 2 or b[2] == x - 1)
                     and (b[1] - y) * step >= 0]
        stop = (min(b[1] for b in neighbors) - 1 if step < 0 else
                max(b[3] for b in neighbors))
        floor[y - step:stop:step, x] = -1


def _rooms(z, floor, bays, target):
    # A rectangle's mean signature describes the denoised region it belongs to.
    signatures = [z[b:d, a:c, 2:].mean(axis=(0, 1)) for a, b, c, d in bays]
    edges = []
    for i, (a, b, c, d) in enumerate(bays):
        for j, (e, f, g, h) in enumerate(bays[:i]):
            if a == g + 1 and min(d, h) - max(b, f) >= 3:
                seam = np.s_[max(b, f):min(d, h), g]
            elif (b == h + 1 or f == d + 1) and a == e:
                seam = np.s_[min(d, h), a:c]
            else:
                continue
            distance = np.linalg.norm(signatures[i] - signatures[j])
            edges.append((distance, i, j, seam))

    labels = list(range(1, len(bays) + 1))
    while len(set(labels)) > target:
        def cost(edge):
            distance, i, j, _ = edge
            return distance + .45 * (labels.count(labels[i]) + labels.count(labels[j]))
        choices = [e for e in edges if labels[e[1]] != labels[e[2]]]
        if not choices:
            break
        _, i, j, _ = min(choices, key=cost)
        labels = [labels[i] if label == labels[j] else label for label in labels]

    for label, (a, b, c, d) in zip(labels, bays):
        floor[b:d, a:c] = label
    for _, i, j, seam in edges:
        if labels[i] == labels[j]:
            floor[seam] = labels[i]
    # Remove posts at the crossing of two erased seams.
    for y, x in zip(*np.where(floor == 0)):
        if y and x and floor[y-1, x] > 0 and np.count_nonzero(
                floor[y-1:y+2, x-1:x+2] == floor[y-1, x]) == 8:
            floor[y, x] = floor[y-1, x]


def _finish(floor, rng, exits):
    h, w = floor.shape
    tiles = np.full((h, w), ' ')
    for y, x in zip(*np.nonzero(floor)):
        tiles[y-1:y+2, x-1:x+2] = '#'
    tiles[floor > 0] = '.'
    tiles[floor < 0] = 'H'
    doors, outer = [], []
    for y, x in zip(*np.where(tiles == '#')):
        if not (0 < y < h - 1 and 0 < x < w - 1):
            continue
        for dy, dx in ((1, 0), (0, 1), (-1, 0), (0, -1)):
            a = floor[y-dy, x-dx]
            if not a or tiles[y-dx, x-dy] != '#' or tiles[y+dx, x+dy] != '#':
                continue
            b = floor[y+dy, x+dx]
            if b and a < b:
                doors.append((a != -1, rng.random(), a, b, y, x))
            if tiles[y+dy, x+dx] == ' ':
                end = a == -1 and floor[y-2*dy, x-2*dx] == -1
                outer.append((end, y, x, rng.random()))

    # Prefer direct hall doors, then join any rooms behind them via shared walls.
    groups = {i: i for i in np.unique(floor)}
    for _, _, a, b, y, x in sorted(doors):
        if groups[a] != groups[b]:
            tiles[y, x] = 'D'
            groups = {i: groups[a] if v == groups[b] else v for i, v in groups.items()}

    chosen = []
    for _ in range(exits):
        def merit(candidate):
            end, y, x, noise = candidate
            distance = min((abs(y-r) + abs(x-c) for r, c in chosen), default=0)
            return (end, distance + noise)
        if not outer:
            break
        _, y, x, _ = max(outer, key=merit)
        tiles[y, x] = 'E'
        chosen.append((y, x))
        outer = [p for p in outer if abs(y-p[1]) + abs(x-p[2]) > 1]
    return tiles


def generate(width, height, seed):
    """Return a wreck plan as ASCII rows for sizes 13x13 and up."""
    if min(width, height) < 13:
        raise ValueError('both dimensions must be at least 13')
    rng = np.random.default_rng(seed)
    transpose = width < height or (width == height and rng.random() < .5)
    w, h = max(width, height), min(width, height)
    z = _denoise(rng, h, w)
    floor = np.zeros((h, w), dtype=int)
    # The central spine must leave at least three tiles for each bank.
    mid = h // 2
    spread = min(mid - 6, h - mid - 7, h // 12)
    center = max(range(mid - spread, mid + spread + 1), key=lambda y: z[y, :, 0].mean())
    extra = int(center < h - 7 and z[center, :, 0].mean() > .1 and (h-center-4) % 4 != 3)
    floor[center:center + extra + 1, 2:-2] = -1
    bays = []
    _bank(z, floor, bays, center - 2, -1)
    _bank(z, floor, bays, center + extra + 2, 1)
    target = round(np.interp(w*h, [169, 529, 1353], [4, 10, 20]))
    exits = round(np.interp(w*h, [169, 529, 1353], [4, 5, 8]))
    _rooms(z, floor, bays, target)
    tiles = _finish(floor, rng, exits)
    return [''.join(row) for row in (tiles.T if transpose else tiles)]


if __name__ == '__main__':
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('width', type=int)
    parser.add_argument('height', type=int)
    parser.add_argument('seed', type=int)
    args = parser.parse_args()
    print('\n'.join(generate(args.width, args.height, args.seed)))
