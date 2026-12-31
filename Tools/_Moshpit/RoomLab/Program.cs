using System;
using System.Runtime.InteropServices.JavaScript;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

public static partial class Lab
{
    public static void Main() { }

    // Retain distinct deck entries. The caller maps their indices to the actual YAML room types.
    [JSExport]
    public static string Plan(int seed, int x, int y, string settings)
    {
        var values = Array.ConvertAll(settings.Split(','), int.Parse);
        var size = new Vector2i(values[0], values[1]);
        var layout = new StructurePrototype
        {
            Size = size,
            TargetRooms = values[2],
            Entrances = values[3],
            MinRoom = values[4],
            MaxRoom = values[5],
            AnnexChance = values[6] / 100f,
            Recess = values[7],
            LayoutWeights = new()
            {
                [StructureMethod.Graph] = values[8],
                [StructureMethod.Accretion] = values[9],
                [StructureMethod.Wfc] = values[10],
                [StructureMethod.Diffusion] = values[11],
                [StructureMethod.Partition] = values[12],
            },
            Rooms = new Compartment[values[13]],
            Wall = "wall",
            Passage = "passage",
        };
        for (var i = 0; i < layout.Rooms.Length; i++)
            layout.Rooms[i] = new Compartment { Floor = "floor" };
        var plan = StructureGenerator.GenerateSection(layout, seed, new Vector2i(x, y), wallsOnly: true);
        var cells = new char[size.X * size.Y];
        Array.Fill(cells, '.');
        int Offset(Vector2i cell) => (size.Y / 2 - cell.Y) * size.X + cell.X + size.X / 2;
        var deck = new char[plan.Rooms.Count];
        for (var i = 0; i < plan.Rooms.Count; i++)
        {
            var room = plan.Rooms[i];
            deck[i] = (char) ('A' + Array.IndexOf(layout.Rooms, room.Type));
            foreach (var cell in room.Cells)
                cells[Offset(cell)] = (char) (256 + i);
        }
        foreach (var cell in plan.HallwayTiles)
            cells[Offset(cell)] = '~';
        foreach (var cell in plan.Fixtures.Keys)
            cells[Offset(cell)] = '#';
        return $"{plan.Method},{new string(deck)},{new string(cells)}";
    }
}
