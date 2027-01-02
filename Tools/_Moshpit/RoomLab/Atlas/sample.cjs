// Run the actual standalone file in isolated browser pages. The exported
// raster contains only walls, walkable passages and visible department colors.
const { chromium } = require('playwright');
const { mkdirSync, writeFileSync, readFileSync } = require('node:fs');
const { resolve, join } = require('node:path');
const { pathToFileURL } = require('node:url');
const { createHash } = require('node:crypto');
const [, , file, directory, count = 60, workers = 3] = process.argv;

async function sample({ seed, mode, half, cx = 0, cy = 0 }) {
    const options =
        mode === 'legacy'
            ? {
                  ...classic,
                  method: 'ContinuousDiffusion',
                  distribution: 'cauchy',
                  hallChance: 98,
                  mergeChance: 10,
                  corridorDoors: false,
                  corridorWindows: false,
                  wideChance: 80
              }
            : mode === 'old' ? gameMarch : longMarch;
    const plan = new Growth({ ...options, seed });
    const limit = Math.ceil(Math.hypot(Math.abs(cx) + half, Math.abs(cy) + half)) + 14;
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
    const rows = [], floors = [];
    // Keep room-to-room openings out of the corridor count in hallways.py.
    // The feature survey still sees the original visible colors alone.
    let missing = 0;
    for (let y = half; y >= -half; y--) {
        const row = [], floor = [];
        for (let x = -half; x <= half; x++) {
            const k = tileKey(cx + x, cy + y),
                id = plan.tiles.get(k);
            if (id == null) {
                // The old generator can leave a void between four corners.
                if (offsets.some((d) => plan.tiles.get(k + d) !== WALL))
                    throw Error(`Unfinished floor at ${x},${y}`);
                missing++;
            }
            floor.push(!id ? 0 : id < 0 ? 1 : plan.rooms[id].theme === -1 ? 2 : 3);
            row.push(!id ? 0 : id < 0 ? 1 : plan.rooms[id].theme + 2);
        }
        rows.push(String.fromCharCode(...row));
        floors.push(String.fromCharCode(...floor));
    }
    return { image: btoa(rows.join('')), floor: btoa(floors.join('')), missing };
}

async function main() {
    mkdirSync(directory, { recursive: true });
    const half = 208;
    const seeds = Array.from({ length: Number(count) }, (_, i) => i + 1);
    const todo = seeds.flatMap((seed) => ['old', 'new'].map((mode) => ({ seed, mode, half })));
    todo.push({ seed: 42, mode: 'legacy', half });
    todo.push({ seed: 42, mode: 'edge', half: 96, cx: -107, cy: -303 });
    const browser = await chromium.launch({
        executablePath: process.env.CHROMIUM || '/usr/bin/chromium',
        args: ['--mute-audio']
    });
    try {
        const pages = await Promise.all(
            Array.from({ length: Number(workers) }, async () => {
                const page = await browser.newPage({ viewport: { width: 800, height: 600 } });
                await page.goto(pathToFileURL(resolve(file)).href + '#method=LongMarch&mixSites=false');
                await page.waitForFunction(() => ready && !failed && !busy);
                await page.evaluate(() => {
                    paused = true;
                });
                return page;
            })
        );
        const themes = await pages[0].evaluate(() => catalogue.rooms.map((r, i) => [r.theme, themeColor[i]]));
        const hash = createHash('sha256').update(readFileSync(file)).digest('hex');
        writeFileSync(join(directory, 'index.json'), JSON.stringify({ seeds, half, themes, hash }));
        await Promise.all(
            pages.map(async (page) => {
                while (todo.length) {
                    const job = todo.shift();
                    const start = Date.now();
                    const { image, floor, missing } = await page.evaluate(sample, job);
                    writeFileSync(join(directory, `${job.mode}-${job.seed}.bin`), Buffer.from(image, 'base64'));
                    writeFileSync(join(directory, `${job.mode}-${job.seed}.floor`), Buffer.from(floor, 'base64'));
                    console.log(job.mode, job.seed, Date.now() - start, 'ms, enclosed voids', missing);
                }
            })
        );
    } finally {
        await browser.close();
    }
}
main().catch((e) => {
    console.error(e);
    process.exitCode = 1;
});
