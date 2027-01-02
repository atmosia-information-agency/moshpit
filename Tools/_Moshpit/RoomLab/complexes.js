// Only the two district styles reserve a whole section. Pick a fresh
// interior for each building independently of the surrounding street walls.
function proposeComplex(plan, x, y, dir, local) {
    // A complex needs an unbroken run of at least 15 tiles ahead of
    // its entrance. Avoid fitting a large rectangle for every narrow gap.
    const anchor = tileKey(x, y);
    for (let distance = 1; distance < 15; distance++) {
        if (plan.tiles.has(anchor + offsets[dir] * distance)) return null;
    }
    const { complexSize, maxRoom, annexChance, recess, entrances, deck } = plan.options;
    const draw = plan.biomes.random(x, y, 0x1644cc27);
    const size = () => clamp(Math.round(complexSize * local.reach * (0.8 + draw() * 0.4)) | 1, 15, march.districts.maxSize);
    const across = size(), depth = size();
    const fit = plan.fit(x, y, dir, across, depth, false, -Math.floor(draw() * across));
    // The section builder requires odd dimensions. Shrink toward the entrance.
    const odd = (n) => n % 2 ? n : n - 1;
    const span = odd(fit.span), length = odd(fit.length);
    if (Math.min(span, length) < 15) return null;
    const start = Math.max(1 - span, fit.start);
    const { x: left, y: bottom, w, h } = footprint(x, y, dir, start, span, length);
    // Scale the layout's room target with floor area. Keep the stream for
    // these footprints independent of the deck and continuous growth draws.
    // Leave room for graph bridges and for the spine of a diffusion hull.
    // Near capacity the builder spends most of its time retrying dense fits.
    const weights = methods.map((key) => plan.options["site_" + key]);
    let roll = draw() * weights.reduce((a, b) => a + b);
    const method = methods.find((_, i) => (roll -= weights[i]) < 0);
    const density = clamp(local.density, 0.5, 1.15) * (method === "Graph" || method === "Diffusion" ? 2 / 3 : 1);
    // Give the building its own exterior walls. The separate one-tile aisle
    // must stay clear even where the section generator puts a room on the edge.
    const innerW = w - 2, innerH = h - 2;
    const target = Math.max(1, Math.round((density * classic.targetRooms * innerW * innerH) / (classic.width * classic.height)));
    // The section algorithms have a stricter size contract than local growth.
    const min = clamp(local.minRoom, 3, 10);
    const spec = [innerW, innerH, target, entrances, min, Math.max(min, maxRoom), annexChance, recess,
        ...methods.map((name) => +(name === method)), deck].join(",");
    return { x: left, y: bottom, w, h, spec, method };
}

// GenerateSection strips part of each outer wall to tile adjacent sections.
// A standalone building has no complementary neighbor. Restore each stretch
// facing a room and keep one of its original approaches as a doorway. The
// outside aisle still connects every entrance, including at a clipped corner.
function restoreFrontage(tiles, start, along, inward, length) {
    for (let i = 1; i < length - 1;) {
        const id = tiles.get(start + i * along + inward);
        if (!(id > 0)) {
            i++;
            continue;
        }
        const approaches = [];
        while (i < length - 1 && tiles.get(start + i * along + inward) === id) {
            const k = start + i++ * along;
            if (tiles.get(k) !== WALL) approaches.push(k);
            tiles.set(k, WALL);
        }
        if (approaches.length) tiles.set(approaches[Math.floor(approaches.length / 2)], PASSAGE);
    }
}

// The outside is one growth footprint. Its passage floor owns the exposed
// faces. Inside it, retain the game's exact compartment cells for furniture.
function importComplex(plan, host, result) {
    const { x, y, w, h } = host;
    const section = decodeSection(x + 1, y + h - 2, w - 2, result);
    const sw = tileKey(x + 1, y + 1), ne = tileKey(x + w - 2, y + h - 2);
    restoreFrontage(section.tiles, sw, 1, stride, w - 2);
    restoreFrontage(section.tiles, sw, stride, 1, h - 2);
    restoreFrontage(section.tiles, ne, -1, -stride, w - 2);
    restoreFrontage(section.tiles, ne, -stride, -1, h - 2);
    const first = plan.rooms.length - 1;
    host.complex = new Int32Array(w * h);
    host.complex.fill(host.id);
    host.area = 2 * (w + h) - 4;
    for (const { cells } of section.rooms.slice(1)) {
        const id = plan.rooms.length;
        const xs = cells.map(xOf), ys = cells.map(yOf);
        const left = Math.min(...xs), bottom = Math.min(...ys);
        const local = plan.biomes.sample(left, bottom);
        const card = plan.theme();
        plan.rooms.push({
            id, cells, x: left, y: bottom, w: Math.max(...xs) - left + 1, h: Math.max(...ys) - bottom + 1,
            theme: plan.biomes.theme(local, left, bottom) ?? card,
            method: host.method, style: host.style, group: id, first: id, parts: 1, area: cells.length,
            parent: host.id, entrance: host.entrance, windowChance: local.windowChance
        });
        plan.departments++;
    }
    for (const [k, tile] of section.tiles) {
        const i = xOf(k) - x, j = yOf(k) - y;
        let owner = host.id;
        if (tile > 0) owner = first + tile;
        else if (tile === WALL) owner = WALL;
        else if (tile === PASSAGE && offsets.some((d) => section.tiles.get(k + d) > 0)) owner = OPENING;
        if (owner === host.id) host.area++;
        host.complex[j * w + i] = owner;
    }
}
