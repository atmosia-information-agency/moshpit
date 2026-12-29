using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Structures;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Maps;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class StructurePreviewCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private StructurePlacementSystem _placement = default!;

    private static readonly ProtoId<StructurePrototype> DefaultPreset = "MoshpitGroundOutpost";
    private static readonly ProtoId<ContentTileDefinition> Ground = "FloorGrass";
    private const int Margin = 4;

    public override string Command => "structurepreview";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2 || !int.TryParse(args[0], out var seed))
        {
            shell.WriteError(Help);
            return;
        }

        var presetId = args.Length == 2 ? args[1] : DefaultPreset.Id;
        if (!_prototypes.TryIndex<StructurePrototype>(presetId, out var preset))
        {
            shell.WriteError(Loc.GetString("cmd-structurepreview-unknown", ("preset", presetId)));
            return;
        }

        var plan = StructureGenerator.Generate(preset, seed);
        var ground = CreateGround(plan);
        var mapId = MapId.Nullspace;
        var success = false;
        try
        {
            // A paused map grid previews the layout without starting a shuttle or running the fixtures.
            var uid = _map.CreateMap(out mapId, runMapInit: false);
            Entity<MapGridComponent> grid = (uid, EntityManager.EnsureComponent<MapGridComponent>(uid));
            _map.SetAmbientLight(mapId, Color.White);
            _map.SetTiles(grid, ground);
            if (!_placement.TryPlace(grid, Vector2i.Zero, plan))
            {
                shell.WriteError(Loc.GetString("cmd-structurepreview-failed"));
                return;
            }

            shell.WriteLine(Loc.GetString("cmd-structurepreview-success", ("map", mapId.ToString()),
                ("method", plan.Method.ToString())));
            if (plan.HallwayWeight is { } weight)
                shell.WriteLine(Loc.GetString("cmd-structurepreview-hallways", ("weight", weight.ToString("0.##"))));
            success = true;
        }
        finally
        {
            if (!success && mapId != MapId.Nullspace)
                _map.DeleteMap(mapId);
        }
    }

    private List<(Vector2i, Tile)> CreateGround(StructurePlan plan)
    {
        var min = Vector2i.Zero;
        var max = Vector2i.Zero;
        foreach (var cell in plan.Tiles.Keys.Concat(plan.Fixtures.Keys))
        {
            min = Vector2i.ComponentMin(min, cell);
            max = Vector2i.ComponentMax(max, cell);
        }

        var grass = new Tile(_tiles[Ground].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var y = min.Y - Margin; y <= max.Y + Margin; y++)
        for (var x = min.X - Margin; x <= max.X + Margin; x++)
            tiles.Add((new Vector2i(x, y), grass));

        return tiles;
    }
}
