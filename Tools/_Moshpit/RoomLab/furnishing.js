// Continuous Room Lab furnishing. The only placement primitive is one tile.
// Blend the inventories of all uses in the department at this location.
function localInventory(plan, theme, x, y, focus) {
    const sources = catalogue.inventory[theme];
    const span = plan.options.driftSpan;
    const i = Math.floor(x / span), j = Math.floor(y / span);
    const u = x / span - i, v = y / span - j;
    const weights = new Map();
    for (const [n, source] of sources.entries()) {
        const sample = (a, b) => plan.biomes.random(i + a, j + b, Math.imul(n + 1, 0x79ce5d51))();
        const signal = (1 - v) * ((1 - u) * sample(0, 0) + u * sample(1, 0)) +
            v * ((1 - u) * sample(0, 1) + u * sample(1, 1));
        const weight = source.weight * Math.exp((signal - 0.5) * 10 * focus) / source.items.length;
        for (const name of source.items) weights.set(name, (weights.get(name) ?? 0) + weight);
    }
    let total = 0;
    const choices = [];
    for (const [name, weight] of weights) {
        const trait = catalogue.traits[name];
        total += weight * trait.weight;
        choices.push({ name, ...trait, until: total });
    }
    return (draw) => choices.find((item) => item.until > draw * total);
}

// A move is safe if all remaining cardinal neighbors can still reach one
// another around the tile. Checking just the surrounding ring is conservative
// and constant time even in a very large department. Keep a free approach to
// the new fixture and to every previously placed fixture it touches.
function accessible(k, free, props) {
    let sides = 0, links = 0;
    for (let d = 0; d < 4; d++) {
        const q = k + offsets[d];
        if (free.has(q)) {
            sides++;
            const turn = offsets[(d + 1) % 4];
            if (free.has(k + turn) && free.has(q + turn)) links++;
        } else if (props.has(q) && !offsets.some((s) => q + s !== k && free.has(q + s))) return false;
    }
    return sides > 0 && links >= sides - 1;
}

function furnishIndividually(plan, room, spec, props) {
    // Use the entire footprint for access and adjacency, including across
    // sampling boundaries. Long rooms can continue runs across these lines.
    const free = new Set();
    const areas = [];
    const add = (cells) => {
        const floor = [];
        for (const k of cells) {
            if (plan.tiles.get(k) !== room.id || plan.seams.has(k)) continue;
            floor.push(k);
            free.add(k);
        }
        if (floor.length) areas.push(floor);
    };
    if (room.cells) add(room.cells);
    else {
        for (const [bottom, top] of furnishingSpans(room.y, room.h, plan.extent)) {
            for (const [left, right] of furnishingSpans(room.x, room.w, plan.extent)) {
                const cells = [];
                for (let y = bottom; y < top; y++) for (let x = left; x < right; x++) cells.push(tileKey(x, y));
                add(cells);
            }
        }
    }
    for (const cells of areas) {
        const center = cells[Math.floor(cells.length / 2)];
        const x = xOf(center), y = yOf(center);
        const local = plan.biomes.sample(x, y);
        const rng = plan.biomes.random(xOf(cells[0]), yOf(cells[0]), 0x365a2d4d);
        const target = Math.round(cells.length * local.fill);
        if (!target) continue;
        const pick = localInventory(plan, spec.theme, x, y, local.furnishFocus);
        const axis = Math.abs(local.rowAxis) > rng() ? +(local.rowAxis < 0) : +(room.h > room.w);
        const candidates = [], byTile = new Map();
        for (const k of cells) {
            if (k === 0) continue;
            let walls = 0, approach = 0;
            for (const d of offsets) {
                if (plan.tiles.get(k + d) === WALL) walls++;
                else if (!free.has(k + d) && !props.has(k + d)) {
                    // Openings, seams, adjacent rooms and unexplored edges.
                    approach = Infinity;
                    break;
                } else if (plan.tiles.get(k + 2 * d) === OPENING) approach++;
            }
            if (!Number.isFinite(approach)) continue;
            const across = axis ? xOf(k) : yOf(k);
            const row = Math.cos(2 * Math.PI * across / local.rowSpacing);
            const score = row * local.rowOrder * 1.65 - approach * local.entranceSpace * 3;
            const candidate = { k, score, wall: walls > 0 };
            candidates.push(candidate);
            byTile.set(k, candidate);
        }
        // Sample both the whole floor and the neighborhood of existing
        // fixtures. An item can start a new line anywhere, even mid-room.
        const placed = [];
        for (let n = 0; n < target && candidates.length; n++) {
            let item = pick(rng());
            const anchor = placed.length ? placed[Math.floor(rng() * placed.length)] : null;
            if (anchor && anchor.role !== 'plant' && rng() < local.runBias * 0.55) item = anchor;
            let best = -Infinity, at;
            const start = Math.floor(rng() * candidates.length);
            const tries = Math.min(14, candidates.length);
            for (let t = 0; t < tries + (anchor ? 4 : 0); t++) {
                const c = t >= tries ? byTile.get(anchor.k + offsets[t - tries]) :
                    candidates[(start + Math.floor(t * candidates.length / tries)) % candidates.length];
                if (!c || !free.has(c.k)) continue;
                let score = c.score + rng() * 2.4;
                if (c.wall) score += 2.6 * (item.wall + local.wallPull);
                let touching = 0;
                for (let d = 0; d < 4; d++) {
                    const other = props.get(c.k + offsets[d]);
                    if (!other) continue;
                    touching++;
                    if (item.role === 'plant' && other.role === 'plant') score = -Infinity;
                    if (item.role === other.role) {
                        if (item.name === other.name) score += local.runBias * 1.6;
                        if (d % 2 === axis) score += local.rowOrder * 1.5;
                        if (item.role === 'surface' || item.role === 'rack') score += 1.6;
                    }
                    if (pairedSeat(item, other) || pairedSeat(other, item)) score += 3;
                }
                if (touching) score += 4 * (local.grouping - 0.5) - 1.5 * (touching - 1);
                if (score <= best || !accessible(c.k, free, props)) continue;
                at = c.k;
                best = score;
            }
            if (at == null) continue;
            free.delete(at);
            placed.push({ k: at, name: item.name, role: item.role, wall: item.wall });
            props.set(at, { name: item.name, role: item.role, angle: axis });
        }
        stockWorktop(plan, spec.theme, cells, props);
    }
    // A work surface can arrive after its chair. Orient once the room settles.
    for (const [k, item] of props) {
        const facing = offsets.findIndex((d) => pairedSeat(item, props.get(k + d)));
        if (facing >= 0) item.angle = (facing + 1) % 4;
        else if (item.role !== 'surface' && item.role !== 'partition') {
            const d = offsets.findIndex((dir) => free.has(k + dir) && plan.tiles.get(k - dir) === WALL);
            if (d >= 0) item.angle = (d + 1) % 4;
        }
    }
}

function pairedSeat(seat, desk) {
    return seat.role === 'seat' && (desk?.role === 'surface' || desk?.role === 'console');
}

// Reproduce the game's best worktop roll per sampling area. Changing a
// bundle or its weights never consumes a placement or jackpot draw.
function stockWorktop(plan, theme, cells, props) {
    const table = catalogue.loot;
    let best = table.chance, selected, seed;
    for (const k of cells) {
        const item = props.get(k);
        if (!item || !catalogue.supplies.worktops.includes(item.name)) continue;
        const s = plan.options.seed ^ Math.imul(xOf(k), 73856093) ^ Math.imul(yOf(k), 19349663) ^ 0x4ab6745;
        const roll = sequence(s)();
        if (roll < best) {
            best = roll;
            selected = item;
            seed = s;
        }
    }
    if (!selected) return;
    const pick = (pool, draw) => {
        let roll = pool.reduce((sum, entry) => sum + entry.weight, 0) * draw;
        return pool.find((entry) => (roll -= entry.weight) < 0);
    };
    const rng = sequence(seed ^ 0x657ee24d);
    const tier = rng() < table.alternativeChance ? 'alternatives' : 'ordinary';
    const drop = pick(table[tier][theme], rng());
    const bonus = sequence(seed ^ 0x179ced2f);
    selected.tier = tier;
    selected.bundle = drop.items;
    selected.loot = drop.items.join(' + ');
    if (bonus() < table.jackpotChance) {
        const jackpot = pick(table.jackpots, bonus());
        selected.jackpot = jackpot;
        selected.loot += ` · Jackpot · ${jackpot.name} · ${jackpot.items.join(' + ')}`;
    }
}
