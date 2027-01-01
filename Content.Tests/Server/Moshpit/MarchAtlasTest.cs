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
