using System.Numerics;
using Content.Moshpit.Server.LongMarch;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Structures;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Server.Moshpit;

[TestFixture]
public sealed class MarchAtlasTest
{
    [Test]
    public void ChartsOnlyFillGapsAndSightReplacesEvenMatchingPlans()
    {
        var atlas = new MarchAtlas();
        var reader = new MarchNavigator();
        var chart = new MarchMapState(default, Vector2i.Zero, 1,
        [
            0, (byte) MarchMapTile.Door, 0,
            0, (byte) MarchMapTile.Passage, (byte) MarchMapTile.Wall,
            0, 0, 0,
        ]);
        atlas.Remember(Vector2i.Right, MarchMapTile.Machine);
        atlas.Import(chart);
        Assert.That(atlas.Explored(-Vector2.UnitY), Is.True);
        Assert.That(atlas.Explored(Vector2.One), Is.False);
        Assert.That(reader.Changes(atlas), Has.Length.EqualTo(2));
        var cells = atlas.Pages[Vector2i.Zero].Cells;
        Assert.That(MarchMapChunk.IsCharted(cells[0]), Is.True);
        Assert.That(MarchMapChunk.Terrain(cells[0]), Is.EqualTo(MarchMapTile.Passage));
        Assert.That(cells[1], Is.EqualTo((byte) MarchMapTile.Machine));
        atlas.Remember(Vector2i.Zero, MarchMapTile.Passage);
        var correction = reader.Changes(atlas);
        Assert.That(correction, Has.Length.EqualTo(1));
        Assert.That(correction[0].Cells[0], Is.EqualTo((byte) MarchMapTile.Passage));
        atlas.Import(chart);
        Assert.That(reader.Changes(atlas), Is.Empty);
    }

    [Test]
    public void LateJoinResumesPartialSurveyAndCatchesConcurrentEdits()
    {
        var atlas = new MarchAtlas();
        var reader = new MarchNavigator { LastPosition = new Vector2(-0.5f) };
        for (var i = 0; i < MarchNavigator.BatchSize; i++)
            atlas.Remember(new Vector2i(i * MarchMapChunk.Size, 0), MarchMapTile.Passage);

        var local = new Vector2i(-1, -1);
        atlas.Remember(local, MarchMapTile.Door);
        Assert.That(atlas.Explored(reader.LastPosition), Is.True);
        Assert.That(atlas.Explored(new Vector2(-1.5f)), Is.False);
        var first = reader.Changes(atlas);
        Assert.That(first[0].Index, Is.EqualTo(new Vector2i(-1, -1)));
        reader.Close();
        atlas.Remember(local, MarchMapTile.Passage);
        Assert.That(first[0].Cells[^1], Is.EqualTo((byte) MarchMapTile.Door));
        Assert.That(reader.Changes(atlas), Has.Length.EqualTo(1));
        var correction = reader.Changes(atlas);
        Assert.That(correction, Has.Length.EqualTo(1));
        Assert.That(correction[0].Cells[^1], Is.EqualTo((byte) MarchMapTile.Passage));
        Assert.That(reader.Changes(atlas), Is.Empty);

        reader.Disconnect();
        Assert.That(reader.Changes(atlas), Has.Length.EqualTo(first.Length));
    }
}
