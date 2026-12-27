namespace Content.Client.Construction;

public sealed partial class ConstructionSystem
{
    public bool QuickBuild { get; set; } = true;

    internal const int RecentBuildLimit = 12;
    private readonly (string? PrototypeId, bool Pinned)[] _recentBuilds = new (string?, bool)[RecentBuildLimit];
    internal IReadOnlyList<(string? PrototypeId, bool Pinned)> RecentBuilds => _recentBuilds;
    internal event Action? RecentBuildsChanged;

    /// <summary>Record a successful build, not a selection or an attempted craft.</summary>
    public void RecordBuild(string prototypeId)
    {
        if (!TryGetRecipePrototype(prototypeId, out _))
            return;

        var previous = Array.FindIndex(_recentBuilds, slot => slot.PrototypeId == prototypeId);
        var first = Array.FindIndex(_recentBuilds, slot => !slot.Pinned);
        if (first < 0 || first == previous || previous >= 0 && _recentBuilds[previous].Pinned)
            return;

        // Move to the first free position, shifting only unpinned slots up to the old entry.
        string? incoming = prototypeId;
        for (var i = first; i < _recentBuilds.Length; i++)
        {
            ref var slot = ref _recentBuilds[i];
            if (slot.Pinned)
                continue;

            (slot.PrototypeId, incoming) = (incoming, slot.PrototypeId);
            if (incoming == null || i == previous)
                break;
        }

        RecentBuildsChanged?.Invoke();
    }

    internal void ToggleBuildPin(int index)
    {
        ref var slot = ref _recentBuilds[index];
        if (slot.PrototypeId == null)
            return;

        slot.Pinned = !slot.Pinned;
        RecentBuildsChanged?.Invoke();
    }
}
