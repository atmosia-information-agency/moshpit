// Local settings are evaluated at a proposal's anchor, before fitting. Spatial
// noise never consumes a draw from the building, room deck or shortcut streams.
// Each field has a label, bounds and the size of one unit of spatial variation.
const fieldLabels = {
    HallChance: "Start a corridor",
    HallLength: "Corridor median",
    HallWidth: "Corridor width limit",
    Bias: "Axis preference",
    RoomScale: "Room spread (%)",
    MergeChance: "Merge chance",
    LoopChance: "Extra connections",
    WideChance: "Full-width passage at 1:5",
    WindowChance: "Windows"
};
const lowerFirst = (key) => key[0].toLowerCase() + key.slice(1);
const biomeFields = {};
for (const [key, label] of Object.entries(fieldLabels)) {
    const { min, max, unit } = march.fields[key];
    biomeFields[lowerFirst(key)] = [label, min, max, unit];
}
const fieldKeys = Object.keys(biomeFields);
const biomePresets = {
    sprawl: { name: "Sprawl", color: "#87bdaf" },
    arteries: { name: "Arteries", color: "#edac68" },
    warrens: { name: "Warrens", color: "#c2a0d7" },
    network: { name: "Network", color: "#85b9eb" },
    offices: { name: "Offices", color: "#e68c90" },
    depots: { name: "Depots", color: "#c4cd69" }
};
const biomeIds = Object.keys(biomePresets);
// Keep the channel order in MarchParameter. The sliders use percentages
// except for row spacing, which is already in tiles.
function variation(key, label) {
    const { min, max, unit, base, drift } = march.fields[key];
    const values = [label, min, max, unit];
    if (base != null) values.push(Math.round(base * (key === "RowSpacing" ? 1 : 100)), drift);
    return values;
}
const furnitureFields = {
    fill: variation("Fill", "Furniture density"),
    grouping: variation("Grouping", "Clustering"),
    wallPull: variation("WallPull", "Perimeter preference"),
    rowAxis: variation("RowAxis", "Row axis · vertical to horizontal"),
    rowOrder: variation("RowOrder", "Row regularity"),
    rowSpacing: variation("RowSpacing", "Row spacing (tiles)"),
    furnishFocus: variation("FurnishFocus", "Local specialization"),
    runBias: variation("RunBias", "Repeat same fixture"),
    entranceSpace: variation("EntranceSpace", "Door clearance bias")
};
const furnitureKeys = Object.keys(furnitureFields);
const experimentFields = {
    reach: variation("Reach", "Pattern reach"),
    density: variation("Density", "Pattern density"),
    minRoom: variation("MinRoom", "Local minimum span"),
    continueHall: variation("ContinueHall", "Continue corridor"),
    branchHall: variation("BranchHall", "Side branches"),
    hallAfterRoom: variation("HallAfterRoom", "Hall after room"),
    roomAfterHall: variation("RoomAfterHall", "Room after hall"),
    alignment: variation("Alignment", "Parallel / perpendicular"),
    openHalls: variation("OpenHalls", "Remove corridor walls"),
    crossingSpacing: variation("CrossingSpacing", "Local crossing spacing"),
    doors: variation("Doors", "Door frequency bias"),
    ...furnitureFields
};
const experimentKeys = Object.keys(experimentFields);
const allFields = { ...biomeFields, ...experimentFields };
const allKeys = Object.keys(allFields);
// Single-channel patches only choose architectural fields, as in the game.
const patchChannels = allKeys.indexOf("doors") + 1;

const presetKey = (id, field) => (id === "sprawl" && biomeFields[field] ? field : `${id}_${field}`);
function biomeDefaults() {
    if (march.presets.length !== biomeIds.length) throw Error("Update the Room Lab biome labels");
    const values = {};
    for (const [name, field] of Object.entries(march.fields)) values["wall_" + lowerFirst(name)] = field.jumps ?? true;
    for (const key of furnitureKeys) values["base_" + key] = furnitureFields[key][4];
    for (const [i, id] of biomeIds.entries()) {
        const preset = march.presets[i];
        values[presetKey(id, "weight")] = preset.weight;
        values[presetKey(id, "theme")] = preset.themeIndex == null ? "regional" : String(preset.themeIndex);
        for (const [name, value] of Object.entries(preset.values)) values[presetKey(id, lowerFirst(name))] = value;
    }
    return values;
}

// Drift and contours use the same noise distribution with separate seeds and
// caches. Always draw every channel so toggling one cannot move another.
function fieldKnot(cache, seed, i, j, length) {
    const key = tileKey(i, j);
    let values = cache.get(key);
    if (!values) {
        const draw = sequence(seed + Math.imul(i, 73856093) + Math.imul(j, 19349663));
        values = Array.from({ length }, () => draw() * 2 - 1);
        cache.set(key, values);
    }
    return values;
}

// Cubic B-spline weights give smooth tangents across lattice boundaries.
function splineWeights(t) {
    const s = 1 - t;
    return [s ** 3, 4 - 6 * t * t + 3 * t ** 3, 4 - 6 * s * s + 3 * s ** 3, t ** 3];
}

// Each setting has its own continuous signed field. Its zero contours are the
// walls. Sampling the sign directly keeps the result independent of the route
// taken across the building, even where several domains overlap.
class DomainWalls {
    constructor(options, keys) {
        this.seed = options.seed ^ 0x4af26315;
        this.span = options.wallSpan;
        this.knots = new Map();
        this.enabled = keys.map((key) => options["wall_" + key]);
    }

    sample(x, y) {
        x /= this.span;
        y /= this.span;
        const i = Math.floor(x),
            j = Math.floor(y);
        const u = splineWeights(x - i),
            v = splineWeights(y - j);
        const values = new Array(this.enabled.length).fill(0);
        for (let b = 0; b < 4; b++) {
            for (let a = 0; a < 4; a++) {
                const knot = fieldKnot(this.knots, this.seed, i + a - 1, j + b - 1, values.length);
                const weight = (u[a] * v[b]) / 36;
                for (let n = 0; n < values.length; n++) values[n] += knot[n] * weight;
            }
        }
        return values;
    }
}

// Each setting has an independently shifted lattice. In units of the diameter
// limit, each candidate stays inside a cell of side 1.5 (jitter <= .23 plus
// radius <= .5). Two loops of the same color can never grow into a chain.
class BoundedDomains {
    constructor(options, keys) {
        this.options = options;
        this.span = options.domainSize / 2;
        this.enabled = keys.map((key) => options["wall_" + key]);
        this.channels = keys.map((key, n) => {
            const seed = options.seed ^ Math.imul(n + 1, 0x9e3779b1);
            const draw = sequence(seed);
            return { seed, x: draw() * 1.5, y: draw() * 1.5, cells: new Map() };
        });
    }

    candidate(channel, i, j) {
        const key = tileKey(i, j);
        if (channel.cells.has(key)) return channel.cells.get(key);
        const draw = sequence(channel.seed + Math.imul(i, 73856093) + Math.imul(j, 19349663) + 0x51d7348d);
        let loop = null;
        if (draw() * 100 < this.options.jumpChance) {
            const angle = draw() * Math.PI;
            loop = {
                x: channel.x + 1.5 * i + (draw() - 0.5) * 0.46,
                y: channel.y + 1.5 * j + (draw() - 0.5) * 0.46,
                cos: Math.cos(angle),
                sin: Math.sin(angle),
                radius: 0.3 + draw() * 0.2,
                aspect: 0.45 + draw() * 0.55,
                sign: draw() < 0.5 ? -1 : 1,
                rim: Array.from({ length: 12 }, () => (draw() < 0.5 ? 0.52 : 1))
            };
        }
        channel.cells.set(key, loop);
        return loop;
    }

    // Smooth periodic noise around a rotated ellipse gives a single closed
    // contour. The radius is a convex combination of bounded positive samples.
    signal(loop, x, y) {
        const dx = x - loop.x,
            dy = y - loop.y;
        const u = dx * loop.cos + dy * loop.sin;
        const v = (dy * loop.cos - dx * loop.sin) / loop.aspect;
        const distance = Math.sqrt(u * u + v * v);
        const count = loop.rim.length;
        const angle = (Math.atan2(v, u) / (2 * Math.PI) + 0.5) * count;
        const index = Math.floor(angle);
        const weights = splineWeights(angle - index);
        let radius = 0;
        for (let k = 0; k < 4; k++) radius += weights[k] * loop.rim[(index + k) % count];
        return (loop.radius * radius) / 6 - distance;
    }

    // The overlay needs signed values for interpolation. Growth needs just
    // the loops containing the anchor so it can apply their individual steps.
    sample(x, y, loopsOnly = false) {
        x /= this.options.domainSize;
        y /= this.options.domainSize;
        return this.channels.map((channel, n) => {
            const i = Math.round((x - channel.x) / 1.5);
            const j = Math.round((y - channel.y) / 1.5);
            const loop = this.enabled[n] ? this.candidate(channel, i, j) : null;
            const signal = loop ? this.signal(loop, x, y) : -1;
            if (loopsOnly) return signal >= 0 ? loop : null;
            return signal;
        });
    }
}

class BiomeMap {
    constructor(options) {
        this.options = options;
        this.sites = new Map();
        this.knots = new Map();
        this.patches = new Map();
        this.mix = options.method === "LongMarch" && options.mixSites;
        this.keys = this.mix ? allKeys : fieldKeys;
        this.walls = options.jumpModel === "contours" ? new DomainWalls(options, this.keys) : null;
        this.domains = options.jumpModel === "bounded" ? new BoundedDomains(options, this.keys) : null;
        this.total = 0;
        this.profiles = biomeIds.map((id) => {
            this.total += options[presetKey(id, "weight")];
            const values = fieldKeys.map((key) => options[presetKey(id, key)]);
            return { id, values, until: this.total, theme: options[presetKey(id, "theme")] };
        });
        this.extrapolate = this.mix && options.extrapolate;
        // A pattern supplies its own circulation. Roll it less often over
        // deep department biomes, where even a small street breaks up a hive.
        // Accumulate the resulting site probabilities for the preview bar.
        this.styles = {};
        for (const profile of this.profiles) {
            const weights = { Continuous: this.total };
            if (this.mix && options.architecture === "mix") {
                const circulation = profile.values[fieldKeys.indexOf("hallChance")] / 100;
                for (const style of styles) weights[style] = circulation * options[style + "Weight"];
            } else if (this.mix) {
                weights.Continuous = 0;
                weights[options.architecture] = 1;
            }
            const total = Object.values(weights).reduce((a, b) => a + b);
            let until = 0;
            profile.styles = Object.entries(weights).map(([style, weight]) => {
                this.styles[style] = (this.styles[style] ?? 0) + options[presetKey(profile.id, "weight")] * weight / total;
                until += weight;
                return { style, until };
            });
            profile.styleTotal = total;
        }
    }

    random(i, j, salt) {
        return sequence((this.options.seed ^ salt) + Math.imul(i, 73856093) + Math.imul(j, 19349663));
    }

    site(i, j) {
        const key = tileKey(i, j);
        let site = this.sites.get(key);
        if (site) return site;
        const draw = this.random(i, j, 0x52dce729);
        const pick = draw() * this.total;
        const profile = this.profiles.find((item) => item.until > pick);
        const regional = Math.floor(draw() * this.options.deck);
        const theme = profile.theme === "regional" ? regional : Number(profile.theme);
        site = { profile, theme, x: i + (draw() - 0.5) * 0.68, y: j + (draw() - 0.5) * 0.68 };
        // The base profile also supplies the fields under experimental styles.
        // Draw last so varying style weights preserves centers, themes and fields.
        const roll = draw() * profile.styleTotal;
        site.style = profile.styles.find((item) => item.until > roll).style;
        this.sites.set(key, site);
        return site;
    }

    // Jittered Voronoi regions. Include all close runners-up at a junction so
    // crossing a tie between two secondary regions doesn't change the mixture.
    region(x, y) {
        const { regionSize, blend } = this.options;
        x /= regionSize;
        y /= regionSize;
        const band = blend / regionSize;
        let nearest = Infinity,
            primary;
        const nearby = [];
        // The closest lattice point is at most .5 away along each axis, and
        // jitter moves its site by up to .34. Allow for a competitor's jitter too.
        const reach = 0.84 * Math.SQRT2 + 0.34 + band;
        for (let b = Math.ceil(y - reach); b <= y + reach; b++) {
            for (let a = Math.ceil(x - reach); a <= x + reach; a++) {
                const site = this.site(a, b);
                const dx = x - site.x,
                    dy = y - site.y;
                const distance = Math.sqrt(dx * dx + dy * dy);
                if (distance < nearest) {
                    nearest = distance;
                    primary = site;
                }
                if (band && distance < nearest + band) nearby.push({ site, distance });
            }
        }
        if (!band) return { primary, parts: [{ site: primary, weight: 1 }] };
        let total = 0;
        const parts = [];
        for (const { site, distance } of nearby) {
            const u = 1 - (distance - nearest) / band;
            if (u <= 0) continue;
            const weight = u * u * (3 - 2 * u);
            parts.push({ site, weight });
            total += weight;
        }
        for (const part of parts) part.weight /= total;
        return { primary, parts };
    }

    knot(i, j) {
        return fieldKnot(this.knots, this.options.seed ^ 0x318bd83d, i, j, this.keys.length);
    }

    // Separate patches give just one parameter a step change. Their borders,
    // direction and size stay fixed when changing the biome or drift settings.
    jump(x, y) {
        if (!this.options.jumpChance) return null;
        x /= 64;
        y /= 64;
        const i = Math.floor(x),
            j = Math.floor(y);
        for (let b = j - 1; b <= j + 1; b++) {
            for (let a = i - 1; a <= i + 1; a++) {
                const key = tileKey(a, b);
                let patch = this.patches.get(key);
                if (!patch) {
                    const draw = this.random(a, b, 0x26a13d47);
                    patch = {
                        roll: draw() * 100,
                        x: a + draw(),
                        y: b + draw(),
                        radius: 0.23 + draw() * 0.38,
                        // Keep the original eight-channel patch sequence for saved experiments.
                        field: Math.floor(draw() * (this.options.method === "LongMarch" ? (this.mix ? patchChannels : fieldKeys.length) : 8)),
                        sign: draw() < 0.5 ? -1 : 1
                    };
                    this.patches.set(key, patch);
                }
                if (
                    patch.roll < this.options.jumpChance &&
                    (patch.x - x) ** 2 + (patch.y - y) ** 2 < patch.radius ** 2
                )
                    return patch;
            }
        }
        return null;
    }

    sample(x, y, withJumps = true) {
        const { primary, parts } = this.region(x, y);
        const { driftSpan, drift, jumpSize } = this.options;
        const active = withJumps && jumpSize > 0;
        const patch = active && !this.walls && !this.domains ? this.jump(x, y) : null;
        const signals = active && this.walls ? this.walls.sample(x, y) : null;
        const inside = active && this.domains ? this.domains.sample(x, y, true) : null;
        const local = { primary, parts, jump: null, steps: signals || inside ? [] : null };
        x /= driftSpan;
        y /= driftSpan;
        const i = Math.floor(x),
            j = Math.floor(y);
        const smooth = (t) => t * t * (3 - 2 * t);
        const u = smooth(x - i),
            v = smooth(y - j);
        const a = this.knot(i, j),
            b = this.knot(i + 1, j),
            c = this.knot(i, j + 1),
            d = this.knot(i + 1, j + 1);
        const noise = (n) => ((1 - u) * a[n] + u * b[n]) * (1 - v) + ((1 - u) * c[n] + u * d[n]) * v;
        const o = this.options;
        for (let n = 0; n < this.keys.length; n++) {
            const key = this.keys[n];
            const [, min, max, unit] = allFields[key];
            let value;
            const multiplicative = key === "reach" || key === "density" || key === "crossingSpacing";
            if (n < fieldKeys.length) {
                value = (noise(n) * unit * drift) / 100;
                for (const { site, weight } of parts) value += weight * site.profile.values[n];
                // Earlier diffusion saturates before jumps. Mixed sites preserve overshoot.
                if (!this.mix) value = clamp(value, min, max);
            } else if (furnitureFields[key]) {
                const base = o["base_" + key] / (key === "rowSpacing" ? 1 : 100);
                value = base + (o.infillDrift ? noise(n) * drift / 100 * furnitureFields[key][5] : 0);
            } else {
                const strength = o.generalDrift ? drift / 100 : 0;
                const signal = noise(n);
                const offset = signal * strength;
                switch (key) {
                    case "reach": case "density": value = 2 ** offset; break;
                    case "crossingSpacing": value = o.crossingSpacing * 2 ** (2 * offset); break;
                    case "minRoom": value = o.minRoom + offset * 2; break;
                    case "continueHall": case "branchHall": case "doors": value = offset * 2; break;
                    default:
                        value = Math.sign(signal) * Math.max(0, Math.abs(signal) - o.threshold / 100) * strength * 5;
                }
            }
            let step;
            if (signals && this.walls.enabled[n]) {
                const half = (unit * jumpSize) / 200;
                step = signals[n] < 0 ? -half : half;
            } else if (inside?.[n] || patch?.field === n) {
                // Pick the sign once at the center so drift near a bound cannot
                // flip the direction of a jump halfway through the domain.
                const area = inside?.[n] ?? patch;
                if (area.step == null) {
                    const scale = inside ? this.options.domainSize : 64;
                    const center = this.sample(area.x * scale, area.y * scale, false)[key];
                    const offset = (area.sign * unit * jumpSize) / 100;
                    const shifted = multiplicative ? center * 2 ** offset : center + offset;
                    area.step = !this.extrapolate && (shifted > max || shifted < min) ? -offset : offset;
                }
                step = area.step;
            }
            const combined = multiplicative ? value * 2 ** (step ?? 0) : value + (step ?? 0);
            local[key] = this.limit(key, combined, min, max);
            if (step != null) {
                const change = { key, delta: local[key] - this.limit(key, value, min, max) };
                if (local.steps) local.steps.push(change);
                else local.jump = change;
            }
        }
        // Open patches need several broad halls next to each other. Raising
        // only the merge chance mostly joins single-file chains of thin halls.
        if (local.openHalls > o.threshold / 100) {
            local.hallChance += Math.max(0, 100 - local.hallChance) * local.openHalls;
            local.hallWidth += Math.max(0, biomeFields.hallWidth[2] - local.hallWidth) * local.openHalls;
        }
        return local;
    }

    // Round discrete values once, after combining drift and jumps. Zero
    // spacing disables crossings even where a domain increases the spacing.
    limit(key, value, min, max) {
        if (key === "minRoom") value = Math.max(1, Math.round(value));
        if (key === "crossingSpacing" && value) value = Math.max(3, Math.round(value));
        if (key === "rowSpacing") return clamp(Math.round(value), min, max);
        if (furnitureFields[key]) return clamp(value, min, max);
        // Preserve the extremes without turning a modest contour offset
        // into a district-wide loss of corridor dividers.
        if (key === "openHalls") return clamp(value, min, max) ** 3;
        return this.extrapolate ? value : clamp(value, min, max);
    }

    theme(local, x, y) {
        const draw = this.random(x, y, 0x79a585b3);
        if (draw() * 100 >= this.options.themeChance) return null;
        let pick = draw();
        for (const part of local.parts) {
            pick -= part.weight;
            if (pick < 0) return part.site.theme;
        }
        return local.primary.theme;
    }
}
