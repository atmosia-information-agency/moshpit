using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private IResourceManager _resources = default!;

    private static readonly ResPath RecentBuildsPath = new("/moshpit-recent-builds.txt");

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

        SaveRecentBuilds();
    }

    internal void ToggleBuildPin(int index)
    {
        ref var slot = ref _recentBuilds[index];
        if (slot.PrototypeId == null)
            return;

        slot.Pinned = !slot.Pinned;
        SaveRecentBuilds();
    }

    // One line per slot. Pins retain their exact position. Compact unpinned entries if a
    // recipe disappeared so moving a later recipe to the front cannot leave a duplicate.
    private void LoadRecentBuilds()
    {
        try
        {
            if (!_resources.UserData.Exists(RecentBuildsPath))
                return;

            using var reader = _resources.UserData.OpenText(RecentBuildsPath);
            var seen = new HashSet<string>();
            var next = 0;
            for (var i = 0; i < _recentBuilds.Length && reader.ReadLine() is { } line; i++)
            {
                if (line.Length < 2 || line[0] is not ('*' or '-'))
                    continue;

                var id = line[1..];
                if (!TryGetRecipePrototype(id, out _) || !seen.Add(id))
                    continue;

                if (line[0] == '*')
                {
                    _recentBuilds[i] = (id, true);
                    continue;
                }

                while (_recentBuilds[next].Pinned)
                    next++;
                _recentBuilds[next++] = (id, false);
            }
        }
        catch (Exception e)
        {
            Log.Warning($"Could not load recent builds: {e.Message}");
        }
    }

    private void SaveRecentBuilds()
    {
        try
        {
            using var writer = _resources.UserData.OpenWriteText(RecentBuildsPath);
            foreach (var (id, pinned) in _recentBuilds)
                writer.WriteLine($"{(pinned ? '*' : '-')}{id}");
        }
        catch (Exception e)
        {
            Log.Warning($"Could not save recent builds: {e.Message}");
        }

        RecentBuildsChanged?.Invoke();
    }
}
