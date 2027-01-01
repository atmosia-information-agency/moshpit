using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.NPC.Hunting;

/// <summary>One autonomous melee hunter on the Long March floor grid.</summary>
[RegisterComponent, Access(typeof(MarchHunterSystem))]
[AutoGenerateComponentPause]
public sealed partial class MarchHunterComponent : Component, ISerializationHooks
{
    [DataField, ViewVariables(VVAccess.ReadOnly)] public bool Relentless;
    /// <summary>Recognize occupied bags by their exterior and open them in claw range.</summary>
    [DataField] public ProtoId<TagPrototype>? BodyBagTag;
    /// <summary>Minimum damage after material resistance when clawing through a structure.</summary>
    [DataField] public DamageSpecifier? MinimumBreachDamage;

    /// <summary>Estimated fraction of our own breach rate contributed by each hunter taking the same path.</summary>
    [DataField] public float BreachHelp;
    /// <summary>Extra cost of sharing a tile, multiplied by the square of the other route count.</summary>
    [DataField] public float RouteCrowding;
    [DataField] public float Sight = 12;
    [DataField] public TimeSpan Memory = TimeSpan.FromSeconds(8);
    [DataField] public TimeSpan ScanInterval = TimeSpan.FromSeconds(0.25);
    [DataField] public TimeSpan RetryInterval = TimeSpan.FromSeconds(1);
    [DataField] public TimeSpan StuckTimeout = TimeSpan.FromSeconds(1);
    [DataField] public float WaypointTolerance = 0.13f;
    /// <summary>Replan when the goal moves this fraction of the remaining distance to the target.</summary>
    [DataField] public float RepathRatio = 0.5f;

    [ViewVariables] public EntityUid? Target;
    [ViewVariables] public Vector2 LastKnown;
    [ViewVariables] public bool Tracking;
    [ViewVariables, AutoPausedField] public TimeSpan ForgetAt;
    // Set only during the synchronous melee call so other damage from this hunter stays ordinary.
    internal EntityUid? Striking;
    [AutoPausedField] internal TimeSpan NextScan;
    internal EntityUid Grid;
    internal bool Moving;
    internal HuntSearch? Search;
    internal readonly List<HuntStep> Route = new();
    // A failed search rules out that destination, not an explorer who has since moved.
    [AutoPausedField] internal readonly Dictionary<Vector2i, TimeSpan> Unreachable = new();
    internal Vector2i? Avoid;
    [AutoPausedField] internal TimeSpan AvoidUntil;
    internal Vector2i? Approaching;
    [AutoPausedField] internal TimeSpan StuckAt;
    internal DoAfterId? Pry;
    internal EntityUid PryDoor;

    void ISerializationHooks.AfterDeserialization()
    {
        if (BreachHelp is not (>= 0 and < float.PositiveInfinity) || RouteCrowding is not (>= 0 and < float.PositiveInfinity))
            throw new InvalidDataException("Invalid March hunter route weights.");
        if (MinimumBreachDamage != null &&
            (!MinimumBreachDamage.AnyPositive() || MinimumBreachDamage.DamageDict.Values.Any(value => value < 0)))
            throw new InvalidDataException("Invalid March hunter minimum breach damage.");
        if (!(Sight > 0 && float.IsFinite(Sight)) || Memory < TimeSpan.Zero || ScanInterval <= TimeSpan.Zero ||
            RetryInterval <= TimeSpan.Zero || StuckTimeout <= TimeSpan.Zero || WaypointTolerance is not (> 0 and < 0.5f) ||
            RepathRatio is not (> 0 and < float.PositiveInfinity))
            throw new InvalidDataException("Invalid March hunter sight, timing or navigation settings.");
    }
}
