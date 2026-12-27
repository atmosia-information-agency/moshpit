using System;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Construction;

[Serializable, NetSerializable]
public sealed partial class BuildStepEvent : SimpleDoAfterEvent;
