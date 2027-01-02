// A world-space heat field for the continuous generator. Each knot starts with
// independent normal noise for X/Y bay sizes, hall direction, length, width and
// circulation. The values depend only on world coordinates and the layout seed.
class ArchitectureField {
    constructor(seed, spacing) {
        this.seed = seed;
        this.spacing = spacing;
        this.knots = new Map();
        this.rows = new Map();
        this.noise = new Map();
    }

    source(x, y) {
        const key = tileKey(x, y);
        if (this.noise.has(key)) return this.noise.get(key);
        const random = sequence(this.seed + Math.imul(x, 73856093) + Math.imul(y, 19349663));
        const values = [];
        for (let pair = 0; pair < 3; pair++) {
            const angle = 2 * Math.PI * random();
            const radius = Math.sqrt(-2 * Math.log(1 - random()));
            values.push(Math.cos(angle) * radius, Math.sin(angle) * radius);
        }
        this.noise.set(key, values);
        return values;
    }

    // Three steps of [1/4, 1/2, 1/4] diffusion along each axis. Cache the
    // horizontal pass separately so nearby samples can share most of the work.
    knot(x, y, horizontal = false) {
        const key = tileKey(x, y),
            cache = horizontal ? this.rows : this.knots;
        if (cache.has(key)) return cache.get(key);
        const weights = [1, 6, 15, 20, 15, 6, 1];
        const values = [0, 0, 0, 0, 0, 0];
        for (let i = -3; i <= 3; i++) {
            const source = horizontal ? this.source(x + i, y) : this.knot(x, y + i, true);
            // Sum of squared 1D weights is 924. Normalize to unit variance.
            const weight = weights[i + 3] / Math.sqrt(924);
            for (let k = 0; k < values.length; k++) values[k] += weight * source[k];
        }
        cache.set(key, values);
        return values;
    }

    sample(x, y) {
        x /= this.spacing;
        y /= this.spacing;
        const i = Math.floor(x),
            j = Math.floor(y),
            u = x - i,
            v = y - j;
        const a = this.knot(i, j),
            b = this.knot(i + 1, j),
            c = this.knot(i, j + 1),
            d = this.knot(i + 1, j + 1);
        // Neighboring smoothed samples have correlation 792/924 = 6/7.
        const sigma = Math.sqrt((1 - (2 * u * (1 - u)) / 7) * (1 - (2 * v * (1 - v)) / 7));
        return a.map((value, k) => {
            const z = ((value * (1 - u) + b[k] * u) * (1 - v) + (c[k] * (1 - u) + d[k] * u) * v) / sigma;
            // Approximate normal CDF. Reuse the same inverse size distributions
            // as continuous growth, now with locally correlated quantiles.
            return Math.min(1 - Number.EPSILON, 0.5 + 0.5 * Math.tanh(0.79788456 * (z + 0.044715 * z * z * z)));
        });
    }

    proposal(plan, x, y, dir, parent, local) {
        const [width, height, axis, run, breadth, circulation] = this.sample(x, y);
        const { largeChance, distribution } = plan.options;
        const { hallChance, hallLength } = local ?? plan.options;
        const normalX = axes[dir][0] !== 0;
        const parentHall = parent.theme === -1;
        const end = parentHall && normalX === parent.w > parent.h;
        // A spine tends to continue at the ends. Its long walls mostly host
        // banks of rooms with occasional perpendicular branches.
        const rate = hallChance / 100;
        const bias = (circulation - 0.5) * march.circulationBias + (parentHall ? (end ? march.endBias : march.flankBias) : 0);
        // Keep overshoot until the roll. Outside [0,1] the variance term is
        // zero, so a large rate can never reverse the circulation bias.
        let chance = rate + bias * rate * (1 - rate);
        if (local?.minRoom != null) {
            // Reinforce the local majority so mixed sites leave stretches of
            // corridors and deep banks of rooms. Neighbor preferences have
            // most leverage at an even split and fade toward either extreme.
            const variance = Math.max(0, rate * (1 - rate));
            const preference = parentHall
                ? (end ? local.continueHall : local.branchHall) - local.roomAfterHall
                : local.hallAfterRoom;
            chance = rate + variance * (bias + 2 * preference + 4 * (rate - 0.5));
        }
        const hall = plan.random() < chance;
        let across, depth;
        if (hall) {
            let horizontal = parentHall ? normalX : axis > 0.5;
            if (local && plan.biomes.random(x, y, 0x7f4a7c15)() * 100 < Math.abs(local.bias))
                horizontal = local.bias > 0;
            // Reserve some width for the stronger jumps and removal of
            // dividers. Pattern lanes keep their own width distributions.
            const widthScale = plan.biomes?.mix ? 0.8 : 1;
            const limit = Math.max(1, Math.round((local?.hallWidth ?? 3) * widthScale));
            const lanes =
                end && horizontal === normalX
                    ? Math.min(parent.w, parent.h, local ? limit : Infinity)
                    : 1 + Math.floor(breadth * limit);
            const length = plan.hallSpan(run, hallLength);
            across = horizontal === normalX ? lanes : length;
            depth = horizontal === normalX ? length : lanes;
        } else {
            const factor = distribution === "uniform" && plan.random() * 100 < largeChance ? 2 : 1;
            across = plan.span(normalX ? height : width, local?.roomScale, local?.minRoom) * factor;
            depth = plan.span(normalX ? width : height, local?.roomScale, local?.minRoom) * factor;
        }
        // Line up bays from the start of the parent wall. Each bay needs one
        // extra tile for the divider. Let small differences follow the parent.
        const side = axes[(dir + 1) % 4];
        const along = normalX ? parent.h : parent.w;
        const offset = (x - parent.x) * side[0] + (y - parent.y) * side[1] + (side[0] + side[1] < 0 ? along - 1 : 0);
        if (!hall && !parentHall && Math.abs(along - across) <= 1) across = along;
        if (!hall && !parentHall && parent.w !== parent.h && local?.alignment &&
            plan.biomes.random(x, y, 0x53fc4d17)() < Math.abs(local.alignment)) {
            const horizontal = (parent.w > parent.h) !== (local.alignment > 0);
            if ((depth > across) !== (normalX === horizontal)) [across, depth] = [depth, across];
        }
        const start = -(offset % (across + 1));
        return { hall, across, depth, start };
    }
}
