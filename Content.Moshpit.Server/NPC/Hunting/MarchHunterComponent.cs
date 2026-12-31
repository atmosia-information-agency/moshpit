using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.NPC.Hunting;

/// <summary>One autonomous melee hunter on the Long March floor grid.</summary>
[RegisterComponent, Access(typeof(MarchHunterSystem))]
public sealed partial class MarchHunterComponent : Component, ISerializationHooks
{
    [DataField] public bool Relentless;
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

    [ViewVariables] public EntityUid? Target;
    [ViewVariables] public Vector2 LastKnown;
    [ViewVariables] public bool Tracking;
    [ViewVariables] public TimeSpan ForgetAt;
    // Set only during the synchronous melee call so other damage from this hunter stays ordinary.
    internal EntityUid? Striking;
    internal TimeSpan NextScan;
    internal EntityUid Grid;
    internal bool Moving;
    internal HuntSearch? Search;
    internal readonly List<HuntStep> Route = new();
    internal TimeSpan RetryAt;
    internal EntityUid? Unreachable;
    internal TimeSpan ReconsiderAt;
    internal Vector2i? Avoid;
    internal TimeSpan AvoidUntil;
    internal Vector2i? Approaching;
    internal TimeSpan StuckAt;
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
            RetryInterval <= TimeSpan.Zero || StuckTimeout <= TimeSpan.Zero || WaypointTolerance is not (> 0 and < 0.5f))
            throw new InvalidDataException("Invalid March hunter sight, timing or waypoint tolerance.");
    }
}
