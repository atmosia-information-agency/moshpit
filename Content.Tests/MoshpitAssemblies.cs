using System.Reflection;

namespace Content.Tests;

/// <summary>Test hosts load explicit assemblies instead of scanning the game's output directory.</summary>
public static class MoshpitAssemblies
{
    public static readonly Assembly Shared = Assembly.Load("Content.Moshpit.Shared");
    public static readonly Assembly Client = Assembly.Load("Content.Moshpit.Client");
    public static readonly Assembly Server = Assembly.Load("Content.Moshpit.Server");
}
