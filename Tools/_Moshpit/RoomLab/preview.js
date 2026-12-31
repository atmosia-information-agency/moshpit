// Both the C# section plans and continuous growth use the same inspection layers.
const palette = {
    Medical: "#b7e5d7",
    Industrial: "#f4d6a0",
    Security: "#f2bfb5",
    Electronics: "#bcd9f1",
    Crew: "#dac9e9"
};
const corridorColor = "#d3d9d4",
    bare = "#f6f3eb",
    ink = "#203942";
const themeColor = catalogue.rooms.map((r) => palette[r.theme] || bare);
const yOf = (k) => Math.round(k / stride);
const xOf = (k) => k - yOf(k) * stride;

function decodeSection(sx, sy, result) {
    const [method, deck, cells] = result.split(",");
    const rooms = [null, ...Array.from(deck, (c) => ({ theme: c.charCodeAt(0) - 65, cells: [] }))];
    const tiles = new Map();
    const left = sx * p.width - Math.floor(p.width / 2),
        top = sy * p.height + Math.floor(p.height / 2);
    let count = 0;
    for (let i = 0; i < cells.length; i++) {
        const k = tileKey(left + (i % p.width), top - Math.floor(i / p.width));
        const c = cells[i];
        const id = c === "#" ? WALL : c === "." ? PASSAGE : c === "~" ? HALL : cells.charCodeAt(i) - 255;
        if (id > 0) rooms[id].cells.push(k);
        if (id === WALL) count++;
        tiles.set(k, id);
    }
    return { method, rooms, tiles, count };
}

// Derive fixtures from the preset with a separate random stream. The section pass
// ends before game services run, so these are indicative placements in both views.
// A single roll can produce a whole bank of desks, ward bays, or dining tables.
// Repeat the preset's complete arrangements with a walking lane between units.
const layouts = Object.fromEntries(
    Object.entries(catalogue.layouts).map(([name, parts]) => {
        const props = parts.map(({ entity, offset, facing }) => {
            const [x, y] = offset.split(",").map(Number);
            return { x, y, name: entity, angle: facing || 0 };
        });
        return [
            name,
            { name, props, w: 1 + Math.max(...props.map((p) => p.x)), h: 1 + Math.max(...props.map((p) => p.y)) }
        ];
    })
);
function bank(layout, columns, rows) {
    const props = [];
    for (let j = 0; j < rows; j++)
        for (let i = 0; i < columns; i++) {
            for (const part of layout.props)
                props.push({ ...part, x: part.x + i * (layout.w + 1), y: part.y + j * (layout.h + 1) });
        }
    return { name: `${layout.name} · ${columns * rows} bays`, props };
}

// Split the furniture budget across a room, leaving continuous aisles between
// work areas. Use the reserved bounds so exploring farther never shifts the aisles.
function* furnishingSpans(origin, length, bound) {
    const count = Math.max(1, Math.round(length / 12));
    const size = length / count;
    const start = Math.max(0, Math.floor((-bound - origin) / size));
    for (let i = start; i < count; i++) {
        const lo = origin + Math.floor(i * size);
        if (lo > bound) break;
        // Preserve the work-area boundaries, but clip unfinished edges to the
        // generated floor. Growth invalidates the room as it extends the edge.
        const hi = origin + (i + 1 === count ? length : Math.floor((i + 1) * size));
        yield [Math.max(lo, -bound), Math.min(hi, bound + 1)];
    }
}

function furnishingRandom(plan, k) {
    const seed = plan.options?.seed ?? p.seed;
    return sequence(seed + Math.imul(xOf(k), 73856093) + Math.imul(yOf(k), 19349663));
}

function furnish(plan, id) {
    const room = plan.rooms[id];
    if (room.props) return room.props;
    const spec = catalogue.rooms[room.theme],
        props = new Map();
    if (room.cells) {
        furnishArea(plan, spec, room.cells, props);
    } else {
        for (const [bottom, top] of furnishingSpans(room.y, room.h, plan.extent)) {
            for (const [left, right] of furnishingSpans(room.x, room.w, plan.extent)) {
                const cells = [];
                for (let y = bottom; y < top; y++) for (let x = left; x < right; x++) cells.push(tileKey(x, y));
                furnishArea(plan, spec, cells, props);
            }
        }
    }
    // One find per original room. Prefer the area nearest the entrance in a
    // very large room so distant additions don't reroll the item.
    const items = catalogue.supplies.items[spec.theme];
    if (items?.length && props.size) {
        const origin = room.entrance ?? room.cells?.[0] ?? 0;
        let best = Infinity,
            top;
        for (const [k, v] of props) {
            if (!catalogue.supplies.worktops.includes(v.name)) continue;
            const score = Math.hypot(xOf(k) - xOf(origin), yOf(k) - yOf(origin)) + 6 * furnishingRandom(plan, k)();
            if (score < best) {
                top = v;
                best = score;
            }
        }
        if (top) top.loot = items[Math.floor(furnishingRandom(plan, origin)() * items.length)];
    }
    room.props = props;
    return props;
}

function furnishArea(plan, spec, cells, props) {
    if (cells.length < 4) return;
    const rng = furnishingRandom(plan, cells[0]);
    const pick = (arr) => arr[Math.floor(rng() * arr.length)];
    const footprint = new Set(cells),
        before = props.size;
    const usable = cells.filter(
        (k) => k !== 0 && offsets.every((d) => footprint.has(k + d) || plan.tiles.get(k + d) === WALL)
    );
    const free = new Set(usable);
    // Doors and work-area boundaries are kept clear. Check connectivity locally
    // after each whole layout, so the cost doesn't grow with the full room area.
    const connected = () => {
        const visited = new Set(),
            pending = [cells.find((k) => !props.has(k))];
        while (pending.length) {
            const k = pending.pop();
            if (visited.has(k) || props.has(k) || !footprint.has(k)) continue;
            visited.add(k);
            for (const d of offsets) pending.push(k + d);
        }
        return visited.size + props.size - before === cells.length;
    };
    const place = (layout, tries, facing) => {
        for (let i = 0; i < tries && usable.length; i++) {
            const rot = facing ?? Math.floor(rng() * 4),
                anchor = pick(usable),
                added = [];
            for (const part of layout.props) {
                const k = anchor + part.x * offsets[rot] + part.y * offsets[(rot + 1) % 4];
                if (!free.has(k) || props.has(k)) break;
                props.set(k, { name: part.name, angle: (part.angle + rot) % 4, layout: layout.name });
                added.push(k);
            }
            if (added.length === layout.props.length && connected()) return true;
            for (const k of added) props.delete(k);
        }
        return false;
    };
    const target = Math.round(cells.length * 0.17);
    const facing = Math.floor(rng() * 4);
    const large = catalogue.large[spec.theme];
    if (large?.length && target >= 12 && rng() < 0.55) {
        const layout = layouts[pick(large)];
        if (layout.props.length <= target + 2) place(layout, 48);
    }
    if (props.size === before && target >= 8 && rng() < 0.85) {
        const base = layouts[pick(spec.layouts)];
        const repeats = Math.min(4, Math.floor(target / base.props.length));
        for (let n = repeats; n >= 2; n--) {
            const cols = n === 4 ? 2 : base.w <= base.h ? n : 1;
            if (place(bank(base, cols, n / cols), 36)) break;
        }
    }
    while (props.size - before < target - 1) {
        const first = Math.floor(rng() * spec.layouts.length);
        let fit = false;
        for (let i = 0; i < spec.layouts.length; i++) {
            const layout = layouts[spec.layouts[(first + i) % spec.layouts.length]];
            if (props.size - before + layout.props.length > target + 1) continue;
            if (place(layout, 16, rng() < 0.65 ? facing : undefined)) {
                fit = true;
                break;
            }
        }
        if (!fit) break;
    }
    const extras = target - (props.size - before);
    for (let i = 0; i < extras; i++) {
        if (!place({ props: [{ name: pick(spec.fixtures), x: 0, y: 0, angle: 0 }] }, 8)) break;
    }
}

// A wide opening can run along a window's line of sight. Identify it by
// the two corridors it connects, regardless of the window's orientation.
function corridorFloor(plan, k, id = plan.tiles.get(k)) {
    if (id !== OPENING) return plan.rooms[id]?.theme === -1;
    const hall = (t) => plan.rooms[plan.tiles.get(t)]?.theme === -1;
    return (hall(k - 1) && hall(k + 1)) || (hall(k - stride) && hall(k + stride));
}

function fittings(plan, k, id) {
    const { tiles } = plan;
    if (id > 0) return null;
    const clear = (t) => {
        const owner = tiles.get(t);
        return (
            owner != null &&
            owner !== WALL &&
            !(owner > 0 && plan.rooms[owner].theme >= 0 && furnish(plan, owner).has(t))
        );
    };
    const roll = (t) => sequence(p.seed ^ Math.imul(xOf(t), 83492791) ^ Math.imul(yOf(t), 63826361))();
    for (const along of [1, stride]) {
        if (tiles.get(k - along) !== WALL || tiles.get(k + along) !== WALL) continue;
        const across = along === 1 ? stride : 1;
        if (
            plan instanceof Growth &&
            !(id === WALL ? p.corridorWindows : p.corridorDoors) &&
            corridorFloor(plan, k - across) &&
            corridorFloor(plan, k + across)
        )
            continue;
        if (id !== WALL) {
            if (id === HALL || (plan instanceof Growth && id !== OPENING)) continue;
            if (clear(k - across) && clear(k + across) && roll(k) < catalogue.doors)
                return { name: "Door", vertical: along === stride };
            continue;
        }
        // Select non-overlapping pairs along the wall with a solid post between banks.
        const pos = along === 1 ? xOf(k) : yOf(k),
            index = ((pos % 3) + 3) % 3;
        const first = k - index * along;
        if (
            index === 2 ||
            roll(first) >= 0.42 ||
            tiles.get(first - along) !== WALL ||
            tiles.get(first + 2 * along) !== WALL
        )
            continue;
        const pane = (t) => clear(t - across) && clear(t + across) && clear(t - 2 * across) && clear(t + 2 * across);
        if (pane(first) && pane(first + along)) return { name: "Window", vertical: along === stride };
    }
    return null;
}

function paintSymbol(ctx, x, y, prop) {
    const { name, angle, loot } = prop;
    if (scale < 8) {
        const opening = name === "Door" || name === "Window";
        const size = scale * 0.55;
        ctx.fillStyle = opening
            ? name === "Door"
                ? "#9d4f24"
                : "#89e2ed"
            : loot && $("loot").checked
              ? "#df8009"
              : "#557076";
        const w = opening && !prop.vertical ? scale : size,
            h = opening && prop.vertical ? scale : size;
        ctx.fillRect(x - w / 2, y - h / 2, w, h);
        return;
    }
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(scale, scale);
    if (name === "Window" || name === "Door") {
        if (prop.vertical) ctx.rotate(Math.PI / 2);
        ctx.fillStyle = name === "Window" ? "#89e2ed" : "#9d4f24";
        ctx.fillRect(-0.5, -0.21, 1, 0.42);
        ctx.fillStyle = name === "Window" ? "#366473" : "#ffe1a3";
        ctx.fillRect(-0.47, -0.055, 0.94, 0.11);
    } else if ($("furniture").checked) {
        ctx.rotate((-angle * Math.PI) / 2);
        ctx.lineWidth = 0.078;
        ctx.strokeStyle = "#36555a";
        ctx.fillStyle = "#f6f4ebcf";
        if (/Chair|Stool|Plant/.test(name)) {
            if (name.includes("Plant")) ctx.fillStyle = "#6ead88";
            ctx.beginPath();
            ctx.arc(0, 0, 0.255, 0, 2 * Math.PI);
            ctx.fill();
            ctx.stroke();
            ctx.fillStyle = ctx.strokeStyle;
            if (name.includes("Chair")) ctx.fillRect(-0.24, -0.36, 0.48, 0.09);
        } else {
            ctx.fillRect(-0.37, -0.37, 0.74, 0.74);
            ctx.strokeRect(-0.37, -0.37, 0.74, 0.74);
            ctx.fillStyle = ctx.strokeStyle;
            if (name === "Rack") for (const a of [-0.19, 0, 0.19]) ctx.fillRect(-0.27, a - 0.03, 0.54, 0.06);
            else if (name === "Bed") ctx.fillRect(-0.23, -0.27, 0.46, 0.15);
            else if (!name.startsWith("Table")) ctx.fillRect(-0.2, -0.13, 0.4, 0.26);
        }
    }
    if (loot && $("loot").checked) {
        ctx.rotate(Math.PI / 4);
        ctx.fillStyle = "#ffb52e";
        ctx.strokeStyle = "#883a12";
        ctx.lineWidth = 0.09;
        ctx.fillRect(-0.235, -0.235, 0.47, 0.47);
        ctx.strokeRect(-0.235, -0.235, 0.47, 0.47);
    }
    ctx.restore();
}

// Retain a padded image of the settled plan so panning and inspecting its ancestry
// usually need just one blit. The generator itself has no spatial subdivisions.
const backing = document.createElement("canvas");
let buffer = null;
function bufferCovers(ox, oy) {
    return (
        buffer &&
        buffer.scale === scale &&
        buffer.rooms === growth.rooms.length &&
        buffer.extent === growth.extent &&
        Math.abs(buffer.x - ox) <= buffer.margin &&
        Math.abs(buffer.y - oy) <= buffer.margin
    );
}
function drawBuffered(ox, oy, margin) {
    if (!bufferCovers(ox, oy)) {
        const width = w + 2 * margin,
            height = h + 2 * margin;
        backing.width = Math.round(width * ratio);
        backing.height = Math.round(height * ratio);
        const bg = backing.getContext("2d", { alpha: false });
        bg.setTransform(ratio, 0, 0, ratio, 0, 0);
        bg.fillStyle = "#e3e5de";
        bg.fillRect(0, 0, width, height);
        paintPlan(bg, width, height, ox + margin, oy + margin, false);
        buffer = { x: ox, y: oy, scale, margin, extent: growth.extent, rooms: growth.rooms.length };
    }
    ctx.drawImage(backing, ox - buffer.x - margin, oy - buffer.y - margin, w + 2 * margin, h + 2 * margin);
}

function drawRoute(ox, oy) {
    const [x, y] = (hover ? world(...hover) : [cx, cy]).map(Math.round);
    let room = growth.rooms[growth.at(x, y)];
    ctx.lineWidth = 2;
    ctx.strokeStyle = "#166c62";
    ctx.fillStyle = "#166c62";
    while (room) {
        ctx.strokeRect(
            ox + (room.x - 0.5) * scale + 1,
            oy - (room.y + room.h - 0.5) * scale + 1,
            room.w * scale - 2,
            room.h * scale - 2
        );
        if (room.entrance == null) break;
        ctx.beginPath();
        ctx.arc(ox + xOf(room.entrance) * scale, oy - yOf(room.entrance) * scale, scale * 0.36, 0, Math.PI * 2);
        ctx.fill();
        room = growth.rooms[room.parent];
    }
}

function axisLabel(bias) {
    const amount = Math.round(Math.abs(bias));
    return amount ? `${amount}% ${bias > 0 ? "E–W" : "N–S"}` : "Neutral";
}

const wallLegend = {
    hallChance: ["Halls", "#c62c42"],
    hallLength: ["Length", "#2154cb"],
    hallWidth: ["Width", "#00995b"],
    bias: ["Axis", "#8c3cc5"],
    roomScale: ["Room spread", "#e1740e"],
    mergeChance: ["Merge", "#008fa9"],
    loopChance: ["Extra links", "#d23390"],
    wideChance: ["Wide ends", "#918100"]
};

function showBiome(local) {
    const { primary, parts, jump } = local;
    const profile = biomePresets[primary.profile.id];
    const name = $("regionName");
    const tint = document.createElement("i");
    tint.style.background = profile.color;
    name.replaceChildren(tint, `${profile.name} · ${catalogue.rooms[primary.theme].theme}`);
    const { round } = Math;
    const lines = [];
    if (parts.length > 1) {
        const weights = new Map();
        for (const { site, weight } of parts)
            weights.set(site.profile.id, (weights.get(site.profile.id) ?? 0) + weight);
        if (weights.size > 1)
            lines.push(
                [...weights].map(([id, weight]) => `${biomePresets[id].name} ${round(weight * 100)}%`).join(" · ")
            );
    }
    lines.push(
        `Halls ${round(local.hallChance)}% · length ${round(local.hallLength)} · width ≤${round(local.hallWidth)}`,
        `Axis ${axisLabel(local.bias)} · room spread ${round(local.roomScale)}%`,
        `Merge ${round(local.mergeChance)}% · extra ${round(local.loopChance)}% · wide ${round(local.wideChance)}%`
    );
    if (jump) lines.push(`Jump · ${biomeFields[jump.key][0]} ${jump.delta > 0 ? "+" : ""}${round(jump.delta)}`);
    if (p.biomeView === "jumps" && p.jumpModel === "bounded" && !local.steps?.length)
        lines.push("No active domain");
    $("readings").textContent = lines.join("\n");
    const steps = $("steps");
    steps.hidden = !local.steps?.length || p.biomeView !== "jumps";
    if (!steps.hidden) {
        for (const key of fieldKeys)
            $("step-" + key).parentElement.hidden = !local.steps.some((step) => step.key === key);
        for (const { key, delta } of local.steps) {
            const value = round(delta * 10) / 10;
            $("step-" + key).textContent = (value > 0 ? "+" : "") + value;
        }
    }
}

function biomeColor(map, view, x, y) {
    if (view === "jumps") {
        if (map.domains && map.options.jumpSize) {
            const signals = map.domains.sample(x, y);
            let color = null;
            for (let n = 0; n < signals.length; n++) {
                if (signals[n] < 0) continue;
                if (color) return "#e3cfeb";
                color = wallLegend[fieldKeys[n]][1];
            }
            if (color) {
                const pixel = parseInt(color.slice(1), 16);
                return `rgb(${175 + (pixel >> 16) * 0.3},${175 + ((pixel >> 8) & 255) * 0.3},${175 + (pixel & 255) * 0.3})`;
            }
        }
        if (map.walls || map.domains) return "#e5e8e2";
        const patch = map.jump(x, y);
        return patch && map.options.jumpSize ? `hsl(${(patch.field * 360) / fieldKeys.length} 72% 68%)` : "#e5e8e2";
    }
    if (view === "regions" || view === "themes") {
        const { parts } = map.region(x, y);
        const color = (site) => (view === "regions" ? biomePresets[site.profile.id].color : themeColor[site.theme]);
        if (parts.length === 1) return color(parts[0].site);
        let r = 0,
            g = 0,
            b = 0;
        for (const { site, weight } of parts) {
            const pixel = parseInt(color(site).slice(1), 16);
            r += (pixel >> 16) * weight;
            g += ((pixel >> 8) & 255) * weight;
            b += (pixel & 255) * weight;
        }
        return `rgb(${Math.round(r)},${Math.round(g)},${Math.round(b)})`;
    }
    const [, min, max] = biomeFields[view];
    const t = (map.sample(x, y)[view] - min) / (max - min);
    return `rgb(${Math.round(65 + 190 * t)},${Math.round(130 + 65 * t)},${Math.round(195 - 118 * t)})`;
}

// Trace the same fields used by the generator. Marching squares needs just two
// sample rows and one path per setting, independent of how far the plan extends.
function drawContours(ctx, walls, ox, oy, x0, y0, x1, y1) {
    const step = Math.max(1, Math.floor(Math.min(16 / scale, walls.span / 10)));
    const left = Math.floor(x0 / step) * step;
    const bottom = Math.floor(y0 / step) * step;
    const count = Math.ceil((x1 - left) / step) + 1;
    const row = (y) => Array.from({ length: count }, (_, i) => walls.sample(left + i * step, y));
    const paths = fieldKeys.map(() => new Path2D());
    let lower = row(bottom);
    for (let y = bottom; y < y1; y += step) {
        const upper = row(y + step);
        for (let i = 0; i + 1 < count; i++) {
            const x = left + i * step;
            for (let n = 0; n < paths.length; n++) {
                if (!walls.enabled[n]) continue;
                const a = lower[i][n],
                    b = lower[i + 1][n],
                    c = upper[i + 1][n],
                    d = upper[i][n];
                const sign = a < 0;
                if (sign === (b < 0) && sign === (c < 0) && sign === (d < 0)) continue;
                const points = [];
                if (sign !== (b < 0)) points.push([a / (a - b), 0]);
                if ((b < 0) !== (c < 0)) points.push([1, b / (b - c)]);
                if ((c < 0) !== (d < 0)) points.push([d / (d - c), 1]);
                if ((d < 0) !== sign) points.push([0, a / (a - d)]);
                // A saddle crosses all four edges. Choose the pairing from the
                // bilinear interpolant instead of drawing a false intersection.
                if (points.length === 4 && a * c < b * d) points.push(points.shift());
                for (let t = 0; t < points.length; t += 2) {
                    const [u, v] = points[t],
                        [s, r] = points[t + 1];
                    paths[n].moveTo(ox + (x + step * u) * scale, oy - (y + step * v) * scale);
                    paths[n].lineTo(ox + (x + step * s) * scale, oy - (y + step * r) * scale);
                }
            }
        }
        lower = upper;
    }
    ctx.save();
    ctx.lineCap = "round";
    for (let n = 0; n < paths.length; n++) {
        if (!walls.enabled[n]) continue;
        ctx.lineWidth = 5;
        ctx.strokeStyle = "#fffef3";
        ctx.stroke(paths[n]);
        ctx.lineWidth = 2.5;
        ctx.strokeStyle = wallLegend[fieldKeys[n]][1];
        ctx.stroke(paths[n]);
    }
    ctx.restore();
}

// At overview zoom a single expanding frame may contain hundreds of thousands
// of tiles. Blit one pixel per tile until the full plan is ready for fixtures.
const sketch = document.createElement("canvas");
const rgb = (color) => parseInt(color.slice(1), 16);
const sketchColors = themeColor.map(rgb);
function paintSketch(ctx, plan, ox, oy, x0, y0, x1, y1, types, halls) {
    const width = x1 - x0 + 1,
        height = y1 - y0 + 1;
    if (sketch.width !== width) sketch.width = width;
    if (sketch.height !== height) sketch.height = height;
    const bg = sketch.getContext("2d");
    const image = bg.createImageData(width, height);
    const wall = rgb(ink),
        floor = rgb(bare),
        hall = halls ? rgb(corridorColor) : floor;
    let i = 0;
    for (let y = y1; y >= y0; y--) {
        for (let x = x0; x <= x1; x++, i += 4) {
            const id = plan.tiles.get(tileKey(x, y));
            if (id == null) continue;
            const theme = plan.rooms[id]?.theme;
            const color =
                id === WALL ? wall : theme === -1 ? hall : types && theme >= 0 ? sketchColors[theme] : floor;
            image.data[i] = color >> 16;
            image.data[i + 1] = (color >> 8) & 255;
            image.data[i + 2] = color & 255;
            image.data[i + 3] = 255;
        }
    }
    bg.putImageData(image, 0, 0);
    ctx.save();
    ctx.imageSmoothingEnabled = false;
    ctx.drawImage(sketch, ox + (x0 - 0.5) * scale, oy - (y1 + 0.5) * scale, width * scale, height * scale);
    ctx.restore();
}

function paintPlan(ctx, w, h, originX, originY, expanding) {
    const types = $("types").checked,
        halls = $("halls").checked,
        doors = $("doors").checked,
        windows = $("windows").checked;
    const props = $("furniture").checked,
        loot = $("loot").checked,
        symbols = [];
    const xStart = Math.floor(cx - w / (2 * scale)),
        xEnd = Math.ceil(cx + w / (2 * scale));
    const yStart = Math.floor(cy - h / (2 * scale)),
        yEnd = Math.ceil(cy + h / (2 * scale));
    if (expanding && scale < 8) {
        paintSketch(ctx, growth, originX, originY, xStart, yStart, xEnd, yEnd, types, halls);
        return;
    }
    // Keep the map aligned to world coordinates. Reuse samples across a few
    // tiles at overview zoom and always inspect the exact tile on hover.
    const overlay = !expanding && growth?.biomes && p.biomeView !== "plan";
    const step = Math.max(1, Math.floor(12 / scale));
    const colors = new Map();
    for (let y = yStart; y <= yEnd; y++) {
        if (overlay && y % step === 0) colors.clear();
        for (let x = xStart; x <= xEnd; x++) {
            const plan = planAt(x, y),
                k = tileKey(x, y),
                id = growth && paused ? growth.at(x, y) : plan?.tiles.get(k);
            if (id == null) continue;
            const tx = originX + x * scale,
                ty = originY - y * scale;
            const room = plan.rooms[id];
            const hall =
                id === HALL ||
                room?.theme === -1 ||
                (id === OPENING && !p.corridorDoors && corridorFloor(plan, k, id));
            if (id === WALL) ctx.fillStyle = ink;
            else if (overlay) {
                const i = Math.floor(x / step) * step;
                if (!colors.has(i))
                    colors.set(i, biomeColor(growth.biomes, p.biomeView, i, Math.floor(y / step) * step));
                ctx.fillStyle = colors.get(i);
            } else
                ctx.fillStyle = hall && halls ? corridorColor : types && room ? themeColor[room.theme] || bare : bare;
            ctx.fillRect(tx - scale / 2, ty - scale / 2, scale, scale);
            if (expanding) continue;
            let symbol;
            if (id > 0 && !hall && (props || loot)) {
                const item = furnish(plan, id).get(k);
                if (props || item?.loot) symbol = item;
            } else if ((windows && id === WALL) || (doors && id < 0)) symbol = fittings(plan, k, id);
            if (symbol) symbols.push([tx, ty, symbol]);
        }
    }
    if ($("grid").checked && scale >= 8) {
        ctx.beginPath();
        ctx.strokeStyle = "#38586024";
        ctx.lineWidth = 1;
        for (let x = ((originX - scale / 2) % scale) + 0.5; x < w; x += scale) {
            ctx.moveTo(x, 0);
            ctx.lineTo(x, h);
        }
        for (let y = ((originY - scale / 2) % scale) + 0.5; y < h; y += scale) {
            ctx.moveTo(0, y);
            ctx.lineTo(w, y);
        }
        ctx.stroke();
    }
    for (const [x, y, symbol] of symbols) paintSymbol(ctx, x, y, symbol);
    if (overlay && p.biomeView === "jumps" && p.jumpSize) {
        const walls = growth.biomes.domains ?? growth.biomes.walls;
        if (walls) drawContours(ctx, walls, originX, originY, xStart, yStart, xEnd, yEnd);
    }
}
