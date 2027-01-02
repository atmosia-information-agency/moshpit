using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Moshpit.Shared.Structures;

/// <summary>Fixed survey point of a generated wall map or handheld, even after it changes hands.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class MarchMapComponent : Component
{
    public EntityUid Grid;
    public Vector2i Origin;
    public bool Shared;
}
