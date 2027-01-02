// Run the packaged Room Lab, including the actual WebAssembly district worker.
const { chromium } = require('playwright');
const { mkdirSync, writeFileSync, readFileSync } = require('node:fs');
const { resolve, join } = require('node:path');
const { pathToFileURL } = require('node:url');
const { createHash } = require('node:crypto');
const [, , file, directory, count = 32, workers = 3, first = 1] = process.argv;

async function survey(seed) {
    const started = performance.now();
    const radius = 16, limit = catalogue.distance + 96;
    const plan = new Growth({ ...longMarch, seed });
    // The full disk has millions of floor tiles. Store the same owner IDs in
    // a bounded array instead of a hash table with one entry per coordinate.
    const half = limit + branchLead + 80, size = 2 * half + 1, start = half * size + half;
    const missing = -2147483648;
    const ids = new Int32Array(size * size).fill(missing);
    const index = (k) => {
        const y = yOf(k), x = k - y * stride;
        if (Math.abs(x) > half || Math.abs(y) > half) throw Error('Growth exceeded the route raster');
        return start + x + y * size;
    };
    const key = (i) => tileKey(i % size - half, Math.floor(i / size) - half);
    const tiles = {
        get(k) {
            const id = ids[index(k)];
            return id === missing ? undefined : id;
        },
        has(k) {
            return this.get(k) != null;
        },
        set(k, id) {
            ids[index(k)] = id;
        },
    };
    for (const [k, id] of plan.tiles) tiles.set(k, id);
    plan.tiles = tiles;
    while (plan.radius <= limit) {
        plan.grow(limit, Infinity, Infinity);
        if (plan.pending) {
            const { x, y, spec } = plan.pending;
            const reply = await new Promise((resolve) => {
                worker.onmessage = (event) => resolve(event.data);
                worker.postMessage({ x, y, spec, seed });
            });
            if (reply.error) throw Error(reply.error);
            plan.finishComplex(reply.result);
        }
    }
    if (plan.extent >= half - 2) throw Error('Insufficient border for route search');
    const generated = performance.now();
    const dirs = [1, size, -1, -size];
    // Start at the origin. Anchor at the nearest clear tile to the seeded
    // beacon bearing, approximating the server's section-local search.
    const angle = sequence(seed ^ 0x349ac71)() * 2 * Math.PI;
    const tx = catalogue.distance * Math.cos(angle), ty = catalogue.distance * Math.sin(angle);
    const occupied = new Uint8Array(ids.length);
    const walkable = (i) => {
        const id = ids[i];
        if (id === missing || id === WALL) return false;
        if (id > 0 && plan.rooms[id].theme >= 0 && !plan.rooms[id].props) {
            for (const k of furnish(plan, id).keys()) occupied[index(k)] = 1;
        }
        return !occupied[i];
    };
    let target, best = Infinity;
    for (let y = Math.round(ty) - 8; y <= Math.round(ty) + 8; y++) {
        for (let x = Math.round(tx) - 8; x <= Math.round(tx) + 8; x++) {
            const d = (x - tx) ** 2 + (y - ty) ** 2, i = start + x + y * size;
            if (d >= best || !walkable(i)) continue;
            best = d;
            target = i;
        }
    }
    if (!target || best >= 64 || !walkable(start)) throw Error('No clear endpoint');

    // Bare shortest distances are a consistent lower bound for A* on the
    // furnished floor. Furnish only rooms actually encountered by the search.
    const queue = new Int32Array(ids.length), lower = new Int32Array(ids.length).fill(-1);
    let head = 0, tail = 1;
    queue[0] = target;
    lower[target] = 0;
    while (head < tail) {
        const i = queue[head++];
        for (const d of dirs) {
            const q = i + d;
            if (ids[q] === missing || ids[q] === WALL || lower[q] >= 0) continue;
            lower[q] = lower[i] + 1;
            queue[tail++] = q;
        }
    }
    if (lower[start] < 0) throw Error('Disconnected beacon');
    const distance = new Int32Array(ids.length).fill(-1), previous = new Int8Array(ids.length);
    const buckets = [];
    let priority = lower[start], pending = 1;
    buckets[priority] = [start];
    distance[start] = 0;
    while (pending) {
        while (!buckets[priority]?.length) priority++;
        const i = buckets[priority].pop();
        pending--;
        if (distance[i] + lower[i] !== priority) continue;
        if (i === target) break;
        for (let dir = 0; dir < 4; dir++) {
            const q = i + dirs[dir], next = distance[i] + 1;
            if (lower[q] < 0 || (distance[q] >= 0 && distance[q] <= next) || !walkable(q)) continue;
            distance[q] = next;
            previous[q] = dir;
            (buckets[next + lower[q]] ??= []).push(q);
            pending++;
        }
    }
    if (distance[target] < 0) throw Error('Furniture blocked the route');
    const steps = distance[target], route = [];
    for (let i = target;; i -= dirs[previous[i]]) {
        route.push(i);
        if (i === start) break;
    }
    route.reverse();
    if (steps !== route.length - 1) throw Error('Invalid path');

    // Expand from every route tile at once. A find counts once, at the
    // shortest walk to a cardinally adjacent tile, never through a wall.
    head = tail = 0;
    distance.fill(-1);
    for (const i of route) {
        distance[i] = 0;
        queue[tail++] = i;
    }
    const finds = new Map(), floor = Array(radius + 1).fill(0);
    while (head < tail) {
        const i = queue[head++], depth = distance[i];
        floor[depth]++;
        for (const d of dirs) {
            const q = i + d;
            if (ids[q] === missing) throw Error('Route search clipped by growth frontier');
            if (distance[q] >= 0) continue;
            if (walkable(q)) {
                if (depth < radius) {
                    distance[q] = depth + 1;
                    queue[tail++] = q;
                }
            } else if (occupied[q] && !finds.has(q)) {
                const room = plan.rooms[ids[q]], k = key(q), prop = room.props.get(k);
                if (prop.bundle) {
                    finds.set(q, {
                        x: xOf(k),
                        y: yOf(k),
                        depth,
                        theme: catalogue.rooms[room.theme].theme,
                        tier: prop.tier,
                        items: prop.bundle,
                        jackpot: prop.jackpot?.name,
                    });
                }
            }
        }
    }
    const path = route.slice(1).map((i) => 'ENWS'[previous[i]]).join('');
    return {
        seed,
        path,
        x: xOf(key(target)),
        y: yOf(key(target)),
        bare: lower[start],
        steps,
        floor,
        finds: [...finds.values()],
        growthMs: Math.round(generated - started),
        searchMs: Math.round(performance.now() - generated),
    };
}

async function main() {
    if (!directory || ![count, workers, first].every((n) => Number.isSafeInteger(+n) && +n > 0)) {
        throw Error('Usage: node sample.cjs LAB.html DIRECTORY [COUNT [WORKERS [FIRST_SEED]]]');
    }
    mkdirSync(directory, { recursive: true });
    const browser = await chromium.launch({
        executablePath: process.env.CHROMIUM || '/usr/bin/chromium',
        args: ['--mute-audio'],
    });
    const seeds = Array.from({ length: Number(count) }, (_, i) => i + Number(first));
    const queue = [...seeds];
    try {
        await Promise.all(Array.from({ length: Number(workers) }, async () => {
            while (queue.length) {
                const seed = queue.shift();
                const page = await browser.newPage({ viewport: { width: 640, height: 480 } });
                await page.goto(pathToFileURL(resolve(file)).href + '#method=LongMarch&mixSites=false');
                await page.waitForFunction(() => ready && !failed && !busy);
                await page.evaluate(() => {
                    paused = true;
                });
                if (seed === seeds[0]) {
                    const config = await page.evaluate(() => ({
                        loot: catalogue.loot,
                        distance: catalogue.distance,
                    }));
                    const hash = createHash('sha256').update(readFileSync(file)).digest('hex');
                    writeFileSync(join(directory, 'index.json'), JSON.stringify({ ...config, hash, seeds }));
                }
                const result = await page.evaluate(survey, seed);
                writeFileSync(join(directory, `${seed}.json`), JSON.stringify(result));
                console.log(
                    seed,
                    result.steps,
                    'steps,',
                    result.finds.length,
                    'finds, ms',
                    result.growthMs,
                    result.searchMs,
                );
                await page.close();
            }
        }));
    } finally {
        await browser.close();
    }
}
main().catch((e) => {
    console.error(e);
    process.exitCode = 1;
});
