"""Compare corridor coverage and walking access on paired Room Lab samples."""

from pathlib import Path
import sys
import json

import numpy as np
from numba import njit

# Openings are walkable, including between two departments. Only floor
# belonging to a hall (including courts and streets) counts towards a hit.
WALL, OPENING, HALL, ROOM = range(4)
LIMIT = 48


@njit
def arrivals(floor, starts):
    width = floor.shape[1]
    tiles = floor.ravel()
    seen = np.zeros(tiles.size, np.int32)
    queue = np.empty(1 + 2 * LIMIT * (LIMIT + 1), np.int32)
    first = np.full((len(starts), 3), LIMIT + 1)
    for i, start in enumerate(starts):
        seen[start] = i + 1
        queue[0] = start
        head, end, halls, target = 0, 1, 0, 1
        for distance in range(1, LIMIT + 1):
            # Finish each layer before checking the cumulative fraction so
            # the result is independent of neighbor order and orientation.
            stop = end
            while head < stop:
                k = queue[head]
                head += 1
                for d in (-width, -1, 1, width):
                    q = k + d
                    if tiles[q] == WALL or seen[q] == i + 1:
                        continue
                    seen[q] = i + 1
                    queue[end] = q
                    end += 1
                    halls += tiles[q] == HALL
            while target <= 3 and 10 * halls >= target * end:
                first[i, target - 1] = distance
                target += 1
            if target > 3 or stop == end:
                break
    return first


def measure(path, seed):
    floor = np.fromfile(path, np.uint8).reshape(417, 417)
    # The origin is (208, 208), north up. Match the 384-square playtest crop.
    crop = floor[17:401, 16:400]
    walk = crop != WALL

    def blocks(mask):
        return mask.reshape(12, 32, 12, 32).sum(axis=(1, 3))

    rooms = blocks(crop == ROOM) / blocks(walk)
    y, x = np.where(floor[LIMIT:-LIMIT, LIMIT:-LIMIT] == ROOM)
    eligible = (y + LIMIT) * floor.shape[1] + x + LIMIT
    if not len(eligible):
        raise ValueError(f'No eligible room starts for {path}')
    starts = np.random.default_rng(seed).choice(eligible, min(512, len(eligible)), replace=False)
    first = arrivals(floor, starts)
    return np.r_[np.mean(crop[walk] == HALL), np.mean(crop[walk] != ROOM),
                 np.mean(rooms < 0.05), np.mean(rooms > 0.80),
                 [(first[:, i] <= d).mean() for i in range(3) for d in (12, 24, 48)]]


def summary(root, seeds, mode):
    samples = [measure(root / f'{mode}-{seed}.floor', seed) for seed in seeds]
    return np.mean(samples, axis=0)


if __name__ == '__main__':
    root = Path(sys.argv[1])
    print('Percentages by seed, averaged equally. BFS columns show hits by 12, 24 and 48 steps.')
    print('mode   halls   pass.   >95%P   >80%R     BFS 10%              BFS 20%              BFS 30%')
    seeds = json.loads((root / 'index.json').read_text())['seeds']
    for mode in ['old', 'new']:
        print(f'{mode:5}', ' '.join(f'{v:6.2f}' for v in summary(root, seeds, mode) * 100))
