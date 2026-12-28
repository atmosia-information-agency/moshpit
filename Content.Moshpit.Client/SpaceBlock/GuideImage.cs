using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client.Guidebook.Richtext;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Moshpit.Client.SpaceBlock;

/// <summary>Show a guide illustration at native size, shrinking it to fit narrow pages.</summary>
public sealed class GuideImage : TextureRect, IDocumentTag
{
    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!args.TryGetValue("Path", out var path))
            return false;

        TexturePath = path;
        HorizontalAlignment = HAlignment.Center;
        Stretch = StretchMode.KeepAspectCentered;
        control = this;
        return true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = TextureSizeTarget;
        return availableSize.X < size.X ? size * (availableSize.X / size.X) : size;
    }
}
