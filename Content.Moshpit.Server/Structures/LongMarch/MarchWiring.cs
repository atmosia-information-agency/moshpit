using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Structures;
using Content.Server.Power.Components;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Plan each APC's branches from generated fixtures, independently of which sections are loaded.</summary>
internal sealed class MarchWiring(MarchPowerPrototype power, Vector2i size, int baySize,
    IPrototypeManager prototypes, IComponentFactory factory)
{
    private sealed class Branches
    {
        public readonly List<Vector2i> Devices = new();
        public readonly List<Vector2i> Generators = new();
    }

    // Retain only the electrical survey and endpoints, never neighboring tile or entity plans.
    private readonly Dictionary<Vector2i, List<MarchCircuit>> _sources = new();
    private readonly Dictionary<Vector2i, List<(Vector2i At, float Watts)>> _devices = new();
    private readonly Dictionary<Vector2i, Branches> _branches = new();
    private readonly Dictionary<EntProtoId, float?> _loads = new();
    private readonly float _output = RatedOutput(prototypes.Index(power.Generator), factory);
    private readonly int _reach = Math.Max(power.WiringRange, 3 * baySize);

    // The APC may be just outside the section, its device another range away, and a competing
    // APC one range beyond that. Finish the entire last section before caching any of it.
    public int Lookahead => _reach + 2 * power.WiringRange + (int) Math.Ceiling(size.Length);

    public void Connect(Vector2i section, MarchSection result, MarchPlan plan)
    {
        var center = section * size;
        var bounds = new Box2i(center - size / 2, center + size / 2);
        if (!_sources.ContainsKey(section))
            _sources.Add(section, result.Circuits.FindAll(source => bounds.Contains(source.Apc)));

        foreach (var index in Nearby(bounds, _reach))
        foreach (var source in Sources(index, plan))
        {
            if (Distance(source.Apc, bounds.ClosestPoint(source.Apc)) > _reach)
                continue;
            if (!_branches.TryGetValue(source.Apc, out var branches))
            {
                if (!_devices.ContainsKey(section))
                    _devices.Add(section, Inspect(center, result));
                _branches.Add(source.Apc, branches = Route(source, plan));
            }

            foreach (var device in branches.Devices)
                Wire(source.Apc, device, power.LowVoltage);
            foreach (var generator in branches.Generators)
            {
                Wire(source.Substation, generator, power.HighVoltage);
                if (!bounds.Contains(generator))
                    continue;
                var offset = generator - center;
                result.Plan.Fixtures[offset] = power.Generator;
                result.Plan.Rotations[offset] = Angle.Zero;
                // A former worktop can no longer hold supplies or share a light's footprint.
                result.Drops.Remove(offset);
                result.Lights.Remove(offset);
            }
        }

        void Wire(Vector2i at, Vector2i end, EntProtoId cable)
        {
            foreach (var tile in MarchPower.Run(at, end))
            {
                if (bounds.Contains(tile))
                    result.Utilities.Add((tile - center, cable));
            }
        }
    }

    private Branches Route(MarchCircuit source, MarchPlan plan)
    {
        var branches = new Branches();
        var demand = 0f;
        foreach (var terminal in source.Local.Values)
            demand += Load(terminal) ?? 0;

        var origin = new Box2i(source.Apc, source.Apc);
        foreach (var index in Nearby(origin, power.WiringRange))
        foreach (var (at, watts) in Devices(index, plan))
        {
            var distance = Distance(source.Apc, at);
            if (distance > power.WiringRange || !Closest(source.Apc, at, distance, plan))
                continue;
            branches.Devices.Add(at);
            demand += watts;
        }

        foreach (var spare in source.Spares)
        {
            if (demand <= _output * (1 + branches.Generators.Count))
                break;
            branches.Generators.Add(spare);
        }
        return branches;
    }

    // Assign each terminal once, breaking equal-distance ties in world coordinates.
    private bool Closest(Vector2i apc, Vector2i device, int distance, MarchPlan plan)
    {
        foreach (var index in Nearby(new Box2i(device, device), distance))
        foreach (var other in Sources(index, plan))
        {
            var at = other.Apc;
            var steps = Distance(at, device);
            if (steps < distance || steps == distance && (at.X < apc.X || at.X == apc.X && at.Y < apc.Y))
                return false;
        }
        return true;
    }

    private List<MarchCircuit> Sources(Vector2i index, MarchPlan plan)
    {
        if (!_sources.TryGetValue(index, out var sources))
            _sources.Add(index, sources = plan.Sources(index, power.EngineeringTheme));
        return sources;
    }

    private List<(Vector2i At, float Watts)> Devices(Vector2i index, MarchPlan plan)
    {
        if (!_devices.TryGetValue(index, out var devices))
            _devices.Add(index, devices = Inspect(index * size, plan.Section(index, survey: true)));
        return devices;
    }

    private IEnumerable<Vector2i> Nearby(Box2i bounds, int distance)
    {
        var half = size / 2;
        var min = ((Vector2) (bounds.BottomLeft + half - Vector2i.One * distance) / size).Floored();
        var max = ((Vector2) (bounds.TopRight + half + Vector2i.One * distance) / size).Floored();
        for (var y = min.Y; y <= max.Y; y++)
        for (var x = min.X; x <= max.X; x++)
        {
            var index = new Vector2i(x, y);
            var center = index * size;
            var nearest = bounds.ClosestPoint(center);
            if (Distance(nearest, new Box2i(center - half, center + half).ClosestPoint(nearest)) > distance)
                continue;
            yield return index;
        }
    }

    private List<(Vector2i At, float Watts)> Inspect(Vector2i center, MarchSection section)
    {
        var devices = new List<(Vector2i, float)>();
        var local = new HashSet<Vector2i>();
        foreach (var circuit in section.Circuits)
            local.UnionWith(circuit.Local.Keys);
        foreach (var (offset, entity) in section.Plan.Fixtures)
        {
            if (!local.Contains(center + offset) && Load(entity) is { } watts)
                devices.Add((center + offset, watts));
        }
        foreach (var (offset, light) in section.Lights)
        {
            if (Load(light.Entity) is { } watts)
                devices.Add((center + offset, watts));
        }
        return devices;
    }

    private float? Load(EntProtoId id)
    {
        if (_loads.TryGetValue(id, out var cached))
            return cached;
        var prototype = prototypes.Index(id);
        if (!prototype.TryComp<ApcPowerReceiverComponent>(out var receiver, factory) || !receiver.NeedsPower ||
            receiver.PowerDisabled || !prototype.HasComp<ExtensionCableReceiverComponent>(factory))
            return _loads[id] = null;
        var watts = receiver.Load;
        if (prototype.TryComp<PowerStateComponent>(out var state, factory))
            watts = Math.Max(watts, Math.Max(state.IdlePowerDraw, state.WorkingPowerDraw));
        return _loads[id] = watts;
    }

    private static float RatedOutput(EntityPrototype generator, IComponentFactory factory)
    {
        if (!generator.TryComp<PowerSupplierComponent>(out var supply, factory) || !supply.Enabled ||
            !float.IsFinite(supply.MaxSupply) || supply.MaxSupply <= 0)
            throw new InvalidOperationException($"Long March generator {generator.ID} needs an enabled power supply with positive output.");
        return supply.MaxSupply;
    }

    private static int Distance(Vector2i a, Vector2i b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
}
