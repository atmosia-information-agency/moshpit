using System.Linq;
using Content.Moshpit.Shared.Structures;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class InfiniteBuildingCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InfiniteBuildingSystem _buildings = default!;

    public override string Command => "infinitebuilding";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var seed))
        {
            shell.WriteError(Help);
            return;
        }

        var preview = _prototypes.EnumeratePrototypes<StructurePreviewPrototype>().Single();
        var map = _buildings.Create(_prototypes.Index(preview.InfiniteLayout), seed);
        shell.WriteLine(Loc.GetString("cmd-infinitebuilding-success", ("map", map.ToString()), ("seed", seed.ToString())));
    }
}
