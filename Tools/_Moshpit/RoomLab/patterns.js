// A pattern proposes just one room or hall on the current face. Immediately
// after building a piece, give its intended connections a head start in the
// normal growth queue. They still have to fit and sample their own biome.
function patternProposal(plan, x, y, dir, parent, local) {
    const style = local.primary.style;
    if (style === "Continuous" || style === "Walled" || style === "Open") return null;
    const { reach, density, hallWidth, roomScale, bias } = local;
    const draw = plan.biomes.random(x, y, 0x372afe56);
    const min = local.minRoom;
    const size = (n, low, high) => plan.biomes.extrapolate ? Math.max(1, Math.round(n)) : clamp(Math.round(n), low, high);
    const bay = Math.max(min, size((5 + Math.sqrt(Math.max(0, roomScale) / 100)) / Math.sqrt(density), 4, 10));
    const lanes = size(hallWidth / 2, 1, 3);
    const along = dir % 2 ? parent.w : parent.h;
    const centered = (span) => -Math.floor(span / 2);
    const room = (role, width = bay, depth = bay) =>
        ({ role, hall: false, across: width, depth, start: centered(width) });
    const hall = (role, width, depth) =>
        ({ role, hall: true, across: width, depth, start: centered(width) });
    const role = parent.style === style ? parent.role : null;
    switch (style) {
        case "Clusters": {
            // Bridge ends seed a hub. Its neighbors grow small attached suites
            // before sending a narrow link out to another hub.
            if (!role || (role === "Bridge" && along <= 3)) return room("Hub", bay + 3, bay + 3);
            if (role === "Suite" && draw() < 0.6 / density)
                return hall("Bridge", Math.min(lanes, 2), size((15 + draw() * 12) * reach, 9, 48));
            return room("Suite", bay, Math.max(min, bay - 1));
        }
        case "Wings": {
            if (role === "Spine" && along >= 10) {
                const depth = size(17 * reach, 8, 36);
                return hall("Branch", lanes, depth);
            }
            if (role === "Branch" && along >= 6) return room("Bay", bay, Math.max(min, bay - 1));
            if (role === "Bay" && draw() < 0.55) return room("Bay");
            // Line up successive spines with the local axis, even from a side entrance.
            const horizontal = role === "Spine" ? parent.w > parent.h : bias >= 0;
            const length = size(41 * reach, 20, 72);
            const width = Math.max(3, lanes + 1);
            const spine = horizontal === (dir % 2 === 0) ? hall("Spine", width, length) : hall("Spine", length, width);
            spine.pitch = 2 * bay + lanes + 3;
            return spine;
        }
        case "Courts": {
            if (role === "Court") return room("Frontage", bay, Math.max(min, bay - 1));
            if (role === "Frontage" && draw() < 0.25) return hall("Arcade", lanes + 1, bay);
            const court = hall("Court", size(18 * reach, 10, 34), size(14 * reach, 9, 28));
            court.pitch = bay + 1;
            return court;
        }
    }
}

// Favor the ends of bridges, regularly spaced side branches, and a ring of
// rooms facing each court. Nothing beyond the current piece is reserved.
function preferredFace(room, x, y, dir) {
    const length = dir % 2 ? room.w : room.h;
    const index = dir % 2 ? x - room.x : y - room.y;
    if (room.role === "Bridge") return length <= 2 && index === 0;
    if (room.role === "Spine" && length < 10) return index === Math.floor(length / 2);
    if (!room.pitch) return false;
    const count = Math.max(1, Math.round(length / room.pitch));
    const slot = Math.floor(index * count / length);
    return index === Math.floor((slot + 0.5) * length / count);
}
