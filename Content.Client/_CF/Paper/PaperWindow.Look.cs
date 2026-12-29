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

    private FormattedMessage CFDress(FormattedMessage message)
    {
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
