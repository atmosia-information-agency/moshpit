using System;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.LongMarch;

[Serializable, NetSerializable]
public sealed partial class ResetMarchTrapEvent : SimpleDoAfterEvent;
