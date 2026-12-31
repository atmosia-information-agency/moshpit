// Local settings are evaluated at a proposal's anchor, before fitting. Spatial
// noise never consumes a draw from the building, room deck or shortcut streams.
// Each field has a label, bounds and the size of one unit of spatial variation.
const biomeFields = {
    hallChance: ["Start a corridor", 0, 100, 34],
    hallLength: ["Corridor median", 6, 90, 22],
    hallWidth: ["Corridor width limit", 1, 10, 3],
    bias: ["Axis preference", -100, 100, 65],
    roomScale: ["Room spread (%)", 25, 400, 100],
    mergeChance: ["Merge chance", 0, 100, 30],
    loopChance: ["Extra connections", 0, 100, 35],
    wideChance: ["Full-width passage at 1:5", 0, 100, 40]
};
const fieldKeys = Object.keys(biomeFields);
const biomePresets = {
    // The first preset uses the ordinary Growth and Room shape controls.
    sprawl: { name: "Sprawl", color: "#87bdaf", weight: 3 },
    arteries: {
        name: "Arteries",
        color: "#edac68",
        weight: 2,
        hallChance: 94,
        hallLength: 56,
        hallWidth: 5,
        bias: 88,
        roomScale: 100,
        mergeChance: 8,
        loopChance: 18,
        wideChance: 90
    },
    warrens: {
        name: "Warrens",
        color: "#c2a0d7",
        weight: 2,
        hallChance: 95,
        hallLength: 9,
        hallWidth: 2,
        bias: 0,
        roomScale: 50,
        mergeChance: 4,
        loopChance: 8,
        wideChance: 20
    },
    network: {
        name: "Network",
        color: "#85b9eb",
        weight: 2,
        hallChance: 83,
        hallLength: 16,
        hallWidth: 3,
        bias: -32,
        roomScale: 90,
        mergeChance: 24,
        loopChance: 83,
        wideChance: 68
    },
    offices: {
        name: "Offices",
        color: "#e68c90",
        weight: 2,
        hallChance: 14,
        hallLength: 20,
        hallWidth: 2,
        bias: 0,
        roomScale: 55,
        mergeChance: 6,
        loopChance: 35,
        wideChance: 12
    },
    depots: {
        name: "Depots",
        color: "#c4cd69",
        weight: 1,
        hallChance: 24,
        hallLength: 28,
        hallWidth: 8,
        bias: -60,
        roomScale: 340,
        mergeChance: 65,
        loopChance: 48,
        wideChance: 95
    }
};
const biomeIds = Object.keys(biomePresets);
const presetKey = (id, field) => (id === "sprawl" && biomeFields[field] ? field : `${id}_${field}`);
function biomeDefaults() {
    const values = { hallWidth: 3, bias: 0, roomScale: 100 };
    for (const key of fieldKeys) values["wall_" + key] = true;
    for (const [id, preset] of Object.entries(biomePresets)) {
        values[presetKey(id, "weight")] = preset.weight;
        values[presetKey(id, "theme")] = "regional";
        if (id !== "sprawl") for (const key of fieldKeys) values[presetKey(id, key)] = preset[key];
    }
    return values;
}

// Drift and contours use the same noise distribution with separate seeds and
// caches. Always draw every channel so toggling one cannot move another.
function fieldKnot(cache, seed, i, j) {
    const key = tileKey(i, j);
    let values = cache.get(key);
    if (!values) {
        const draw = sequence(seed + Math.imul(i, 73856093) + Math.imul(j, 19349663));
        values = fieldKeys.map(() => draw() * 2 - 1);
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
    constructor(options) {
        this.seed = options.seed ^ 0x4af26315;
        this.span = options.wallSpan;
        this.knots = new Map();
        this.enabled = fieldKeys.map((key) => options["wall_" + key]);
    }

    sample(x, y) {
        x /= this.span;
        y /= this.span;
        const i = Math.floor(x),
            j = Math.floor(y);
        const u = splineWeights(x - i),
            v = splineWeights(y - j);
        const values = new Array(fieldKeys.length).fill(0);
        for (let b = 0; b < 4; b++) {
            for (let a = 0; a < 4; a++) {
                const knot = fieldKnot(this.knots, this.seed, i + a - 1, j + b - 1);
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
    constructor(options) {
        this.options = options;
        this.span = options.domainSize / 2;
        this.enabled = fieldKeys.map((key) => options["wall_" + key]);
        this.channels = fieldKeys.map((key, n) => {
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
        this.walls = options.jumpModel === "contours" ? new DomainWalls(options) : null;
        this.domains = options.jumpModel === "bounded" ? new BoundedDomains(options) : null;
        this.total = 0;
        this.profiles = biomeIds.map((id) => {
            this.total += options[presetKey(id, "weight")];
            const values = fieldKeys.map((key) => options[presetKey(id, key)]);
            return { id, values, until: this.total, theme: options[presetKey(id, "theme")] };
        });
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
        return fieldKnot(this.knots, this.options.seed ^ 0x318bd83d, i, j);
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
                        field: Math.floor(draw() * fieldKeys.length),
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
        for (let n = 0; n < fieldKeys.length; n++) {
            const key = fieldKeys[n];
            const [, min, max, unit] = biomeFields[key];
            const noise = ((1 - u) * a[n] + u * b[n]) * (1 - v) + ((1 - u) * c[n] + u * d[n]) * v;
            let value = (noise * unit * drift) / 100;
            for (const { site, weight } of parts) value += weight * site.profile.values[n];
            value = Math.max(min, Math.min(max, value));
            if (signals && this.walls.enabled[n]) {
                // Center the two levels on the drifting preset value. The full
                // step is one jump unit at 100%, subject to the setting's bounds.
                const half = (unit * jumpSize) / 200;
                const after = Math.max(min, Math.min(max, value + (signals[n] < 0 ? -half : half)));
                local.steps.push({ key, delta: after - value });
                value = after;
            } else if (inside?.[n] || patch?.field === n) {
                // Pick the sign once at the center so drift near a bound cannot
                // flip the direction of a jump halfway through the domain.
                const area = inside?.[n] ?? patch;
                if (area.step == null) {
                    const scale = inside ? this.options.domainSize : 64;
                    const center = this.sample(area.x * scale, area.y * scale, false)[key];
                    const step = (area.sign * unit * jumpSize) / 100;
                    area.step = center + step > max || center + step < min ? -step : step;
                }
                const after = Math.max(min, Math.min(max, value + area.step));
                const change = { key, delta: after - value };
                if (inside) local.steps.push(change);
                else local.jump = change;
                value = after;
            }
            local[key] = value;
        }
        return local;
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
