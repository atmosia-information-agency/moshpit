using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal static class MarchPower
{
    // Replace only footprints already reserved by MarchFurniture's connectivity check.
    // Extras are the south-facing wall mount and underfloor cables, in absolute coordinates.
    public static IReadOnlyList<(Vector2i At, EntProtoId Entity)> Place(MarchPowerPrototype settings,
        int seed, RoomTheme theme, MarchBay bay, Vector2i origin, Vector2i size, MarchFabrication? fabrication)
    {
        var props = bay.Props;
        if (settings.Consoles.TryGetValue(theme, out var consoles))
        {
            // Deal intact consoles without replacement across a whole bay, even when it
            // straddles a streaming boundary. Which desks survived still depends only on position.
            var deck = new List<EntProtoId>();
            foreach (var (at, prop) in props)
            {
                if (prop.Entity != settings.BrokenConsole)
                    continue;
                var roll = new MarchRandom(unchecked(seed ^ at.X * 73856093 ^ at.Y * 19349663 ^ 0x1ce471));
                if (roll.Next() >= settings.ConsoleChance)
                    continue;
                if (deck.Count == 0)
                {
                    foreach (var console in consoles)
                        deck.Add(console);
                }
                var index = (int) (roll.Next() * deck.Count);
                props[at] = (deck[index], prop.Rotation);
                deck.RemoveAt(index);
            }
        }

        if (props.Count == 0)
            return [];

        var random = new MarchRandom(unchecked(seed ^ origin.X * 83492791 ^ origin.Y * 63826361 ^ 0x537ac));
        var island = theme == settings.EngineeringTheme && random.Next() < settings.IslandChance;
        var portable = theme == settings.EngineeringTheme && random.Next() < settings.PortableChance;
        if (!island && !portable && fabrication == null)
            return [];

        var bounds = new Box2i(origin, origin + size - Vector2i.One);
        var generators = new List<Vector2i>();
        var sites = new List<Vector2i>();
        foreach (var (at, prop) in props)
        {
            // Every approach to a door or neighboring bay is on the perimeter. Leave at
            // least one open side for interaction and for pulling portable generators out.
            if (!bounds.Contains(at, false) || at == Vector2i.Zero ||
                props.ContainsKey(at + Vector2i.Down) && props.ContainsKey(at + Vector2i.Up) &&
                props.ContainsKey(at + Vector2i.Left) && props.ContainsKey(at + Vector2i.Right))
                continue;
            if (settings.GeneratorSites.Contains(prop.Entity))
                generators.Add(at);
            else if (!settings.UtilitySites.Contains(prop.Entity))
                continue;
            sites.Add(at);
        }
        Vector2i? feed = null;
        var extras = new List<(Vector2i At, EntProtoId Entity)>();
        if (island && generators.Count > 0 && sites.Count >= 4 && !bounds.Contains(Vector2i.Zero, false))
            PlaceIsland();
        if (portable && generators.Count > 0)
            props[Pick(generators)] = (Pick(settings.Portables), Angle.Zero);
        // Use leftover accessible footprints so fabrication never displaces a working circuit.
        if (fabrication != null && random.Next() < fabrication.Chance)
        {
            var available = new List<Vector2i>();
            foreach (var (at, prop) in props)
            {
                if (fabrication.Sites.Contains(prop.Entity) && at != Vector2i.Zero &&
                    (Open(at + Vector2i.Up) || Open(at + Vector2i.Down) ||
                     Open(at + Vector2i.Left) || Open(at + Vector2i.Right)))
                    available.Add(at);
            }
            if (available.Count > 0)
            {
                var at = Pick(available);
                props[at] = (Pick(fabrication.Machines), Angle.Zero);
                if (feed is { } apc)
                    Wire(apc, at, settings.LowVoltage);
            }
        }
        return extras;

        bool Open(Vector2i at) => bounds.Contains(at) && !props.ContainsKey(at);

        T Pick<T>(IReadOnlyList<T> choices) => choices[(int) (random.Next() * choices.Count)];

        void PlaceIsland()
        {
            var pillars = sites.FindAll(at => !props.ContainsKey(at + Vector2i.Down) &&
                (generators.Count > 1 || at != generators[0]));
            if (pillars.Count == 0)
                return;

            var pillar = Pick(pillars);
            feed = pillar;
            Replace(pillar, settings.Pillar);
            extras.Add((pillar, settings.Apc));
            var generator = Pick(generators);
            Replace(generator, settings.Generator);
            var substation = Pick(sites);
            Replace(substation, settings.Substation);
            var monitor = Pick(sites);
            Replace(monitor, settings.Monitor);

            // CableDeviceNode requires cable directly under each terminal. The monitor
            // observes the HV network but draws its operating power from the APC.
            Wire(generator, substation, settings.HighVoltage);
            Wire(substation, monitor, settings.HighVoltage);
            Wire(substation, pillar, settings.MediumVoltage);
            Wire(pillar, monitor, settings.LowVoltage);
        }

        void Replace(Vector2i at, EntProtoId entity)
        {
            sites.Remove(at);
            generators.Remove(at);
            props[at] = (entity, Angle.Zero);
        }

        void Wire(Vector2i at, Vector2i end, EntProtoId cable)
        {
            while (true)
            {
                // The two HV runs can overlap. Different voltages may share a tile.
                if (!extras.Contains((at, cable)))
                    extras.Add((at, cable));
                if (at == end)
                    return;
                at += at.X != end.X
                    ? new Vector2i(Math.Sign(end.X - at.X), 0)
                    : new Vector2i(0, Math.Sign(end.Y - at.Y));
            }
        }
    }
}
