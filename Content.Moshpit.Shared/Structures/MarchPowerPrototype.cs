using System.Collections.Generic;
using System.IO;
using Content.Shared.APC;
using Content.Shared.NodeContainer;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.Generator;
using Content.Shared.Wall;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

[Prototype]
public sealed partial class MarchPowerPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public EntProtoId BrokenConsole;
    [DataField(required: true)] public double ConsoleChance;
    [DataField(required: true)] public Dictionary<RoomTheme, EntProtoId<ActivatableUIRequiresPowerComponent>[]> Consoles = new();

    [DataField(required: true)] public RoomTheme EngineeringTheme;
    [DataField(required: true)] public HashSet<EntProtoId> GeneratorSites = new();
    [DataField(required: true)] public HashSet<EntProtoId> UtilitySites = new();
    [DataField(required: true)] public double PortableChance;
    [DataField(required: true)] public EntProtoId<PortableGeneratorComponent>[] Portables = [];
    [DataField(required: true)] public double IslandChance;
    /// <summary>Maximum cable distance to additional devices. Zero keeps only the local circuit.</summary>
    [DataField] public int WiringRange;
    [DataField(required: true)] public EntProtoId<NodeContainerComponent> Generator;
    [DataField(required: true)] public EntProtoId<BatteryComponent> Substation;
    [DataField(required: true)] public EntProtoId<WallComponent> Pillar;
    [DataField(required: true)] public EntProtoId<ApcComponent> Apc;
    [DataField(required: true)] public EntProtoId<PowerMonitoringConsoleComponent> Monitor;
    [DataField(required: true)] public EntProtoId<CableComponent> HighVoltage;
    [DataField(required: true)] public EntProtoId<CableComponent> MediumVoltage;
    [DataField(required: true)] public EntProtoId<CableComponent> LowVoltage;

    void ISerializationHooks.AfterDeserialization()
    {
        if (ConsoleChance is not (>= 0 and <= 1) || PortableChance is not (>= 0 and <= 1) ||
            IslandChance is not (>= 0 and <= 1))
            throw new InvalidDataException($"Invalid power equipment probability on {ID}.");
        if (WiringRange < 0)
            throw new InvalidDataException($"Negative wiring range on {ID}.");
        foreach (var (theme, consoles) in Consoles)
        {
            if (consoles.Length == 0)
                throw new InvalidDataException($"Empty {theme} console pool on {ID}.");
        }
        if (Portables.Length == 0 || GeneratorSites.Count == 0)
            throw new InvalidDataException($"Missing portable generators or generator sites on {ID}.");
        if (HighVoltage == MediumVoltage || HighVoltage == LowVoltage || MediumVoltage == LowVoltage)
            throw new InvalidDataException($"Expected three distinct cable types on {ID}.");
    }
}
