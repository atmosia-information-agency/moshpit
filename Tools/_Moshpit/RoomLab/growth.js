// A single growing floor plan. Keys are integer tile coordinates, never section indices.
const stride = 2 ** 26;
const branchLead = 64;
const tileKey = (x, y) => y * stride + x;
const axes = [
    [1, 0],
    [0, 1],
    [-1, 0],
    [0, -1]
];
const offsets = [1, stride, -1, -stride];
const WALL = 0,
    PASSAGE = -1,
    OPENING = -2,
    HALL = -3;

function sequence(seed) {
    let state = seed | 0;
    return () => {
        state = (state + 0x6d2b79f5) | 0;
        let t = Math.imul(state ^ (state >>> 15), state | 1);
        t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
        return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
}

// Convert a fit measured along and across a face into world coordinates.
function footprint(x, y, dir, start, span, length) {
    const [dx, dy] = axes[dir];
    const x0 = x - dy * start, y0 = y + dx * start;
    const x1 = x0 + dx * (length - 1) - dy * (span - 1);
    const y1 = y0 + dy * (length - 1) + dx * (span - 1);
    return { x: Math.min(x0, x1), y: Math.min(y0, y1), w: Math.abs(x1 - x0) + 1, h: Math.abs(y1 - y0) + 1 };
}

class Growth {
    constructor(options) {
        this.options = { ...options };
        this.random = sequence(options.seed);
        this.deal = sequence(options.seed ^ 0x41873);
        this.links = sequence(options.seed ^ 0xa2b00);
        this.deck = [];
        this.tiles = new Map();
        this.pending = null;
        this.complexCount = 0;
        this.rooms = [null]; // Original pieces retain their ancestry after joining.
        this.seams = new Set();
        this.front = [];
        this.radius = 0;
        this.extent = 96;
        this.deferred = [];
        this.loops = this.halls = this.departments = 0;
        this.field =
            ["ContinuousDiffusion", "LongMarch"].includes(options.method) ? new ArchitectureField(options.seed, options.coherence) : null;
        this.biomes = this.field && options.biomes ? new BiomeMap(this.options) : null;
        const initial = this.field?.sample(0, 0);
        const local = this.biomes?.sample(0, 0);
        const w = this.span(initial?.[0], local?.roomScale, local?.minRoom),
            h = this.span(initial?.[1], local?.roomScale, local?.minRoom);
        this.build(-Math.floor(w / 2), -Math.floor(h / 2), w, h, false, null, null, local);
    }

    // Both inverse CDFs have median one. A half-Cauchy is the magnitude of a
    // centered Cauchy. Lomax with shape 2 has a finite mean and a lighter tail.
    static tail(distribution, u) {
        // Sample u in [0,1), so the inverse never reaches its pole.
        return distribution === "cauchy"
            ? Math.tan((u * Math.PI) / 2)
            : (1 / Math.sqrt(1 - u) - 1) / (Math.SQRT2 - 1);
    }

    span(u = this.random(), scale = 100, minRoom = this.options.minRoom) {
        const { maxRoom, roomSpread, distribution } = this.options;
        const factor = Math.max(0, scale) / 100;
        if (distribution === "uniform")
            return minRoom + Math.floor(u * (Math.round(Math.max(0, maxRoom - minRoom) * factor) + 1));
        return Math.min(1_000_000, minRoom + Math.round(roomSpread * factor * Growth.tail(distribution, u)));
    }

    hallSpan(u = this.random(), hallLength = this.options.hallLength) {
        const { distribution } = this.options;
        if (distribution === "uniform") return Math.max(1, Math.round(hallLength * (0.5 + u)));
        const min = Math.max(1, Math.min(march.minHall, Math.floor(hallLength)));
        return clamp(min + Math.round((hallLength - min) * Growth.tail(distribution, u)), 1, 1_000_000);
    }

    // Pausing or zooming out can expose the undrawn part of an enormous wing.
    // Inspect its reserved bounds without advancing the generation sequence.
    at(x, y) {
        if (Math.max(Math.abs(x), Math.abs(y)) <= this.extent) return this.tiles.get(tileKey(x, y));
        for (const r of this.deferred) {
            if (x < r.x - 1 || x > r.x + r.w || y < r.y - 1 || y > r.y + r.h) continue;
            if (x < r.x || x === r.x + r.w || y < r.y || y === r.y + r.h) return WALL;
            return r.complex?.[(y - r.y) * r.w + x - r.x] ?? r.id;
        }
    }

    group(id) {
        let room = this.rooms[id];
        while (room.group !== room.id) room = this.rooms[room.group];
        return room;
    }

    // Wall cleanup and deferred edges can revisit a divider from either side.
    // Use original piece IDs and independent rolls for merging and widening.
    pairRoll(a, b, salt = 0) {
        const pair = Math.imul(Math.min(a, b), 0x9e3779b1) ^ Math.imul(Math.max(a, b), 0x85ebca77);
        return sequence(this.options.seed ^ pair ^ salt)() * 100;
    }

    // A shared wall gets the same odds from either side, even across a sharp border.
    pairChance(a, b, key) {
        return this.biomes ? (a[key] + b[key]) / 2 : this.options[key];
    }

    canJoin(a, b) {
        const { joining } = this.options;
        const theme = this.rooms[a].theme;
        if (this.rooms[a].street && this.rooms[b].street) return true;
        if (theme !== this.rooms[b].theme || joining === "none" || (joining === "halls" && theme !== -1))
            return false;
        let mergeChance = this.pairChance(this.rooms[a], this.rooms[b], "mergeChance");
        if (theme === -1 && this.biomes?.mix) {
            const removal = this.pairChance(this.rooms[a], this.rooms[b], "openHalls");
            mergeChance += removal * (removal > 0 ? 100 - mergeChance : mergeChance);
        }
        if (mergeChance === 0 || mergeChance === 100) return mergeChance === 100;
        return this.pairRoll(a, b) < mergeChance;
    }

    // Use the entire overlap, even when only part of the divider has been drawn.
    crossHalls(a, b, choices, open) {
        const spacing = this.biomes.mix ? Math.round(this.pairChance(a, b, "crossingSpacing")) : this.options.crossingSpacing;
        const horizontal = a.w > a.h;
        if (!spacing || a.w === a.h || b.w === b.h || horizontal !== (b.w > b.h)) return;
        const first = horizontal ? Math.max(a.x, b.x) : Math.max(a.y, b.y);
        const end = horizontal ? Math.min(a.x + a.w, b.x + b.w) : Math.min(a.y + a.h, b.y + b.h);
        const margin = Math.max(1, Math.floor(spacing / 4));
        for (const k of choices) {
            const along = horizontal ? xOf(k) : yOf(k);
            if (along <= first || along >= end - 1 || this.tiles.get(k) !== WALL) continue;
            const i = Math.floor(xOf(k) / spacing), j = Math.floor(yOf(k) / spacing);
            const band = (horizontal ? i : j) * spacing;
            const roll = this.biomes.random(i, j, horizontal ? 0x375abe6 : 0x7ab31)();
            if (along === band + margin + Math.floor(roll * (spacing - 2 * margin)) &&
                !offsets.some((d) => this.tiles.get(k + d) === OPENING)) open(k, OPENING);
        }
    }

    widenPassage(a, b, open) {
        // Measure depth perpendicular to the shared wall. A long flank scores
        // below one even when it overlaps the other corridor by just a few tiles.
        const vertical = a.x + a.w < b.x || b.x + b.w < a.x;
        const ratio = vertical ? Math.max(a.w / a.h, b.w / b.h) : Math.max(a.h / a.w, b.h / b.w);
        if (ratio <= 1) return;
        const chance = (this.pairChance(a, b, "wideChance") * (Math.min(5, ratio) - 1)) / 4;
        if (this.pairRoll(a.id, b.id, 0x3c6ef372) >= chance) return;

        // Include any previously drawn part of this end. An entrance may be
        // just inside the old draw boundary when the rest of the wall appears.
        const x = Math.max(a.x, b.x),
            y = Math.max(a.y, b.y);
        const first = vertical ? tileKey(x - 1, y) : tileKey(x, y - 1);
        const along = vertical ? stride : 1;
        const length = vertical ? Math.min(a.y + a.h, b.y + b.h) - y : Math.min(a.x + a.w, b.x + b.w) - x;
        const end = first + length * along;
        for (let k = first; k < end; k += along) {
            if (this.tiles.get(k) !== OPENING) continue;
            for (let t = first; t < end; t += along) {
                if (this.tiles.get(t) === WALL) open(t, OPENING);
            }
            return;
        }
    }

    join(id, other) {
        let a = this.group(id),
            b = this.group(other);
        if (a === b) return a;
        if (a.parts < b.parts) [a, b] = [b, a];
        b.group = a.id;
        a.parts += b.parts;
        a.area += b.area;
        a.first = Math.min(a.first, b.first);
        if (a.theme === -1) this.halls--;
        else this.departments--;
        return a;
    }

    theme() {
        if (!this.deck.length) {
            this.deck = Array.from({ length: this.options.deck }, (_, i) => i);
            for (let i = this.deck.length - 1; i > 0; i--) {
                const j = Math.floor(this.deal() * (i + 1));
                [this.deck[i], this.deck[j]] = [this.deck[j], this.deck[i]];
            }
        }
        return this.deck.pop();
    }

    // Let some branches get ahead of their neighbors. With a strict radial queue
    // almost every long proposal has space only along the outward axis. The other
    // faces still get a turn near their own radius, so the interior fills in.
    expose(x, y, dir, room) {
        const [dx, dy] = axes[dir];
        x += dx;
        y += dy;
        if (this.tiles.has(tileKey(x, y))) return;
        const delay = room.role && preferredFace(room, x, y, dir) ? -branchLead :
            this.random() < 0.2 ? -this.random() * branchLead : this.random() * 6;
        const priority = Math.floor(Math.sqrt(x * x + y * y) + delay - (room.theme === -1 ? 3 : 0));
        const bin = Math.max(this.radius, priority);
        (this.front[bin] ??= []).push({ x, y, dir });
    }

    grow(limit, steps, deadline) {
        let attempts = 0;
        while (!this.pending && this.radius <= limit && steps > 0) {
            if (++attempts % 32 === 0 && performance.now() >= deadline) break;
            if (this.radius + branchLead + 6 >= this.extent) {
                const previous = this.extent;
                this.extent += 64;
                this.deferred = this.deferred.filter((room) => !this.drawRoom(room, previous));
            }
            const faces = this.front[this.radius];
            if (!faces?.length) {
                delete this.front[this.radius++];
                continue;
            }
            const i = Math.floor(this.random() * faces.length);
            const face = faces[i];
            faces[i] = faces[faces.length - 1];
            faces.pop();
            if (!this.tiles.has(tileKey(face.x, face.y))) {
                this.extend(face);
                steps--;
            }
        }
    }

    // Project the older rectangles (including their walls) onto this face. As the
    // proposed room gets deeper, obstacles can only narrow the interval containing
    // its entrance. Evaluate just those depths, even for an enormous proposed span.
    fit(x, y, dir, width, depth, hall, preferred, min = this.options.minRoom) {
        const [dx, dy] = axes[dir],
            obstacles = [];
        // For small proposals fully inside the tile map, the first occupied tile
        // in each column gives the same constraints without scanning distant rooms.
        const inside = Math.max(Math.abs(x), Math.abs(y)) + Math.max(width, depth) <= this.extent;
        if (inside && 8 * width * depth < this.rooms.length) {
            const anchor = tileKey(x, y),
                along = offsets[dir],
                side = offsets[(dir + 1) % 4];
            for (let lo = 1 - width; lo < width; lo++) {
                const base = anchor + lo * side;
                for (let near = 0; near < depth; near++) {
                    if (!this.tiles.has(base + near * along)) continue;
                    obstacles.push({ near, lo, hi: lo });
                    break;
                }
            }
        } else
            for (let i = 1; i < this.rooms.length; i++) {
                const r = this.rooms[i];
                if (r.cells) continue; // Already covered by the enclosing footprint.
                const left = r.x - 1 - x,
                    right = r.x + r.w - x;
                const low = r.y - 1 - y,
                    high = r.y + r.h - y;
                const near = dx === 1 ? left : dx === -1 ? -right : dy === 1 ? low : -high;
                if (near >= depth || near + (dx ? r.w : r.h) + 1 < 0) continue;
                const lo = dx === 1 ? low : dx === -1 ? -high : dy === 1 ? -right : left;
                const hi = lo + (dx ? r.h : r.w) + 1;
                if (lo < width && hi > -width) obstacles.push({ near, lo, hi });
            }
        obstacles.sort((a, b) => a.near - b.near);
        let left = 1 - width,
            right = width - 1,
            best = 0,
            start,
            end,
            span,
            length;
        const consider = (d) => {
            const w = Math.min(width, right - left + 1);
            const bonus = !hall && w >= min && d >= min ? width * depth : 0;
            const score = w * d + bonus;
            if (score <= best) return;
            best = score;
            start = left;
            end = right - w + 1;
            span = w;
            length = d;
        };
        for (const { near, lo, hi } of obstacles) {
            if (near > 0) consider(near);
            if (hi < 0) left = Math.max(left, hi + 1);
            else if (lo > 0) right = Math.min(right, lo - 1);
            else {
                depth = 0;
                break;
            }
        }
        if (depth) consider(depth);
        start =
            preferred == null
                ? start + Math.floor(this.random() * (end - start + 1))
                : Math.max(start, Math.min(end, preferred));
        return { start, span, length };
    }

    proposal() {
        const { hallChance, largeChance, distribution } = this.options;
        const hall = this.random() * 100 < hallChance;
        const large = distribution === "uniform" && !hall && this.random() * 100 < largeChance;
        const width = hall ? 1 + Math.floor(this.random() * 3) : this.span() * (large ? 2 : 1);
        const length = hall ? this.hallSpan() : this.span() * (large ? 2 : 1);
        // A corridor can run along its parent wall as well as straight out of it.
        const sideways = hall && this.random() < 0.5;
        return { hall, across: sideways ? length : width, depth: sideways ? width : length };
    }

    extend({ x, y, dir }) {
        const along = offsets[dir],
            key = tileKey(x, y);
        const parent = this.tiles.get(key - 2 * along);
        const local = this.biomes?.sample(x, y);
        if (local?.primary.style === "Walled" || local?.primary.style === "Open") {
            const proposal = proposeComplex(this, x, y, dir, local);
            if (proposal) {
                this.pending = { ...proposal, dir, entrance: key - along, parent, local };
                return;
            }
        }
        this.extendContinuous(x, y, dir, key - along, parent, local);
    }

    finishComplex(result) {
        const { x, y, w, h, dir, entrance, parent, local, method } = this.pending;
        this.pending = null;
        // A failed section generator normally substitutes Partition. A biome
        // that didn't choose it should instead grow an ordinary room or hall.
        if (!result.startsWith(method + ",")) {
            const anchor = entrance + offsets[dir];
            this.extendContinuous(xOf(anchor), yOf(anchor), dir, entrance, parent, local);
            return;
        }
        this.build(x, y, w, h, true, entrance, parent, local, { method, result });
    }

    extendContinuous(x, y, dir, entrance, parent, local) {
        const min = local?.minRoom ?? this.options.minRoom;
        const pattern = this.biomes?.mix && patternProposal(this, x, y, dir, this.rooms[parent], local);
        const proposal = pattern || (this.field
            ? this.field.proposal(this, x, y, dir, this.rooms[parent], local)
            : this.proposal());
        const { hall, across, depth } = proposal;
        const { start, span, length } = this.fit(x, y, dir, across, depth, hall, proposal.start, min);
        const rect = footprint(x, y, dir, start, span, length);
        const narrow = span < min || length < min;
        this.build(rect.x, rect.y, rect.w, rect.h, hall || narrow, entrance, parent, local,
            pattern && (hall || !narrow) ? pattern : null);
    }

    build(x, y, w, h, hall, entrance, parent, local, pattern = null) {
        const id = this.rooms.length;
        const room = {
            id,
            x,
            y,
            w,
            h,
            theme: hall ? -1 : this.theme(),
            entrance,
            parent,
            group: id,
            first: id,
            area: w * h,
            parts: 1
        };
        if (local) {
            // Always deal a card so changing regional themes leaves the rest of the deck intact.
            if (!hall) room.theme = this.biomes.theme(local, x, y) ?? room.theme;
            room.mergeChance = local.mergeChance;
            room.loopChance = local.loopChance;
            room.wideChance = local.wideChance;
            room.windowChance = local.windowChance;
            if (this.biomes.mix) {
                room.openHalls = local.primary.style === "Walled" ? 0 : local.openHalls;
                room.crossingSpacing = local.crossingSpacing;
                room.street = hall && local.primary.style === "Open";
            }
        }
        this.rooms.push(room);
        this.last = room;
        room.style = pattern || room.street ? local.primary.style : "Continuous";
        room.role = pattern?.role;
        room.pitch = pattern?.pitch;
        if (pattern?.result) {
            room.method = pattern.method;
            importComplex(this, room, pattern.result);
            this.complexCount++;
        }
        if (hall) this.halls++;
        else this.departments++;
        if (!this.drawRoom(room, -1)) this.deferred.push(room);
    }

    // A draw reserves its full rectangle immediately. Rasterize only nearby tiles,
    // extending long wings in seed order before the growth front reaches them.
    drawRoom(room, previous) {
        const { id, x, y, w, h, theme, entrance, parent } = room;
        const hall = theme === -1,
            tiles = this.tiles,
            bound = this.extent;
        if (previous >= 0) room.props = null;
        const x0 = Math.max(x, -bound),
            y0 = Math.max(y, -bound);
        const x1 = Math.min(x + w - 1, bound),
            y1 = Math.min(y + h - 1, bound);
        for (let j = y0; j <= y1; j++) {
            for (let i = x0; i <= x1; i++) {
                if (Math.abs(j) <= previous && Math.abs(i) <= previous) {
                    i = previous;
                    continue;
                }
                tiles.set(tileKey(i, j), room.complex?.[(j - y) * w + i - x] ?? id);
            }
        }
        const joins = new Map(),
            added = [],
            check = [];
        const edge = (i, j, dir) => {
            if (Math.abs(i) > bound || Math.abs(j) > bound) return;
            const k = tileKey(i, j);
            if (!tiles.has(k)) {
                added.push(k);
                tiles.set(k, WALL);
            } else if (tiles.get(k) === WALL) check.push(k);
            if (
                dir == null ||
                Math.max(Math.abs(i), Math.abs(j)) >= bound ||
                Math.max(Math.abs(i), Math.abs(j)) < previous
            )
                return;
            const neighbor = k + offsets[dir],
                other = tiles.get(neighbor);
            if (other > 0 && !this.seams.has(neighbor)) {
                if (!joins.has(other)) joins.set(other, []);
                joins.get(other).push(k);
            }
            this.expose(i, j, dir, room);
        };
        for (let i = Math.max(x - 1, -bound); i <= Math.min(x + w, bound); i++) {
            const corner = i < x || i === x + w;
            edge(i, y - 1, corner ? null : 3);
            edge(i, y + h, corner ? null : 1);
        }
        for (let j = y0; j <= y1; j++) {
            edge(x - 1, j, 2);
            edge(x + w, j, 0);
        }
        // A pinwheel of four offset corners can enclose an empty cell with
        // no face pointing at it. Complete the wall before thinning. Leave
        // cells opposite an original floor to their queued growth proposals.
        if (this.biomes?.mix) {
            for (const i of [x - 1, x + w]) for (const j of [y - 1, y + h]) {
                if (Math.max(Math.abs(i), Math.abs(j)) >= bound) continue;
                const corner = tileKey(i, j);
                for (const step of offsets) {
                    const k = corner + step;
                    if (tiles.has(k) || !offsets.every((d) => tiles.has(k + d))) continue;
                    if (offsets.some((d) => tiles.get(k + 2 * d) > 0 && !this.seams.has(k + 2 * d))) continue;
                    tiles.set(k, WALL);
                    added.push(k);
                    check.push(k);
                }
            }
        }
        // Reclaimed wall tiles have an owner like the rectangular interiors, but
        // stay clear for walking. Keep them out of the original face/door draws.
        const open = (k, kind) => {
            if (kind > 0) {
                this.seams.add(k);
                this.group(kind).area++;
            }
            tiles.set(k, kind);
            // A new approach invalidates only the rooms sharing it.
            for (const d of offsets) {
                const next = tiles.get(k + d);
                if (next === WALL) check.push(k + d);
                else if (next > 0) this.rooms[next].props = null;
            }
        };
        if (previous < 0 && entrance !== null) {
            // A corner cut can already have given the entrance to an older room.
            if (this.seams.delete(entrance)) this.group(tiles.get(entrance)).area--;
            open(entrance, OPENING);
        }
        for (const [other, choices] of joins) {
            // Keep shortcut draws in sync across merge settings.
            const shortcut = this.links() * 100 < this.pairChance(room, this.rooms[other], "loopChance");
            const door = choices[Math.floor(this.links() * choices.length)];
            if (this.canJoin(id, other)) {
                this.join(id, other);
                for (const k of choices) if (!this.seams.has(k)) open(k, id);
                continue;
            }
            if (
                shortcut &&
                other !== parent &&
                tiles.get(door) === WALL &&
                !offsets.some((d) => tiles.get(door + d) === OPENING)
            ) {
                open(door, OPENING);
                this.loops++;
            }
            if (hall && this.rooms[other].theme === -1 && !room.complex && !this.rooms[other].complex) {
                if (this.biomes) this.crossHalls(room, this.rooms[other], choices, open);
                if (this.biomes || this.options.wideChance) this.widenPassage(room, this.rooms[other], open);
            }
        }
        // Two wings can leave parallel wall rows. Extend the new room into its
        // row and keep the older divider unless the spaces can join.
        const remove = new Set();
        for (const k of added) {
            if (tiles.get(k) !== WALL) continue;
            for (const dx of [-1, 1])
                for (const dy of [-stride, stride]) {
                    if (tiles.get(k + dx) !== WALL || tiles.get(k + dy) !== WALL || tiles.get(k + dx + dy) !== WALL)
                        continue;
                    if (offsets.some((d) => tiles.get(k + d) === id)) remove.add(k);
                }
        }
        for (const k of remove) open(k, id);
        // A diagonal collision can also close a square at the corner of the new wing.
        for (const i of [x - 1, x + w])
            for (const j of [y - 1, y + h]) {
                if (Math.abs(i) > bound || Math.abs(j) > bound) continue;
                const k = tileKey(i, j);
                if (tiles.get(k) !== WALL) continue;
                for (const dx of [-1, 1])
                    for (const dy of [-stride, stride]) {
                        const block = [k, k + dx, k + dy, k + dx + dy];
                        if (!block.every((t) => tiles.get(t) === WALL)) continue;
                        const cut = block.find((t) => offsets.some((d) => tiles.get(t + d) > 0));
                        if (cut !== undefined) open(cut, this.neighbor(cut));
                    }
            }
        // A join or a thinned row can expose the next piece of a divider. Revisit
        // each new edge until the remaining walls have something to separate.
        for (const wall of check) {
            if (tiles.get(wall) !== WALL) continue;
            const owner = this.reclaim(wall);
            if (owner) open(wall, owner);
        }
        return x - 1 > -bound && x + w < bound && y - 1 > -bound && y + h < bound;
    }

    neighbor(k) {
        for (const d of offsets) {
            const other = this.tiles.get(k + d);
            if (other > 0) return other;
        }
    }

    reclaim(k) {
        let owner, firstWall;
        let walls = 0,
            protectedEdge = false;
        for (const d of offsets) {
            const other = this.tiles.get(k + d);
            if (other === WALL) {
                // Leave corners intact. A straight divider can be approached
                // from opposite sides, a projecting tip from three sides.
                walls++;
                if (walls > 2 || (firstWall && firstWall !== -d)) return;
                firstWall = d;
            } else if (other > 0) {
                if (owner && owner !== other && !this.canJoin(owner, other)) protectedEdge = true;
                owner = other;
            } else if (other === OPENING) {
                protectedEdge = true;
            } else return; // Hold the perimeter until both sides are known.
        }
        // A freestanding post between four openings is part of their crossing.
        if (!walls && protectedEdge) return owner ?? OPENING;
        if (!owner || protectedEdge) return;
        for (const d of offsets) {
            const other = this.tiles.get(k + d);
            if (other > 0 && other !== owner) this.join(owner, other);
        }
        return owner;
    }
}
