using Content.Client.CF.Paper;
using Content.Shared.CF.Paper;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Paper.UI;

/// <summary>
/// A paper whose text begins with <c>[page="Diary"/]</c> is shown on that <see cref="CFPaperLookPrototype"/>, in its
/// ink and handwriting.
/// </summary>
public sealed partial class PaperWindow
{
    [Dependency] private IPrototypeManager _cfPrototypes = default!;

    private CFPaperMarks? _cfMarks;

    /// <summary>Set once, so a reader who drags the paper smaller keeps it so.</summary>
    private float _cfHeight;

    private FormattedMessage CFDress(FormattedMessage message)
    {
        _cfMarks?.Orphan();
        _cfMarks = null;
        if (message.Nodes.Count == 0 || message.Nodes[0] is not { Name: "page", Value.StringValue: { } id } page ||
            !_cfPrototypes.TryIndex<CFPaperLookPrototype>(id, out var look))
        {
            return message;
        }

        InitVisuals(new EntityUid(StampDisplay.PlacementSeed), new PaperVisualsComponent
        {
            BackgroundImagePath = look.Background.ToString(),
            BackgroundModulate = look.Tint,
            BackgroundPatchMargin = new Thickness(look.Edge.X, look.Edge.Y, look.Edge.Z, look.Edge.W),
            BackgroundImageTile = look.Tile,
            BackgroundScale = new System.Numerics.Vector2(look.Scale),
            HeaderImagePath = look.Header?.ToString(),
            HeaderMargin = new Thickness(0, 0, 0, 18),
            FooterImagePath = look.Footer,
            ContentMargin = new Thickness(look.Margin.X, look.Margin.Y, look.Margin.Z, look.Margin.W),
            DefaultTextColor = page.Attributes.TryGetValue("ink", out var ink) && ink.ColorValue is { } colour
                ? colour
                : look.Ink,
        });

        // Never taller than the screen it is on.
        if (look.Height is { } height && _cfHeight != height)
        {
            _cfHeight = height;
            SetHeight = Parent is { Height: > 0 } screen ? Math.Min(height, screen.Height) : height;
        }

        if (look.Marks.Count > 0)
        {
            _cfMarks = new CFPaperMarks(look.Marks);
            PaperBackground.AddChild(_cfMarks);
            _cfMarks.SetPositionFirst();
        }

        var hand = page.Attributes.TryGetValue("hand", out var named) && named.StringValue is { } other
            ? other
            : look.Hand.Id;
        var dressed = new FormattedMessage();
        dressed.PushTag(new MarkupNode("hand", new MarkupParameter(hand), null));
        var first = true;
        foreach (var node in message.Nodes)
        {
            if (node.Name == "page")
                continue;

            // The page's own line goes with it.
            var text = first && node.Name == null ? node.Value.StringValue : null;
            first = false;
            dressed.PushTag(text != null && text.StartsWith('\n') ? new MarkupNode(text.Substring(1)) : node);
        }

        dressed.PushTag(new MarkupNode("hand", null, null, true));
        return dressed;
    }
}
