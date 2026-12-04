using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Lobby.UI.PremadeHeroes;

/// <summary>
/// One hero in the premade list: its text on top, wrapped to the row's width, and its button underneath. It lays itself
/// out as <see cref="Content.Client.CF.Adventure.CFAdventureRow"/> does, for the same reason: in a BoxContainer the long
/// text asked for more width than the window had and pushed the button out of it. Here the text is measured against the
/// width the row really has, the button keeps its own size, and anything past the edge is clipped.
/// </summary>
public sealed class CFPremadeHeroRow : Control
{
    private const float Gap = 4f;

    private readonly Control _text;
    private readonly Control _button;

    public CFPremadeHeroRow(Control text, Control button)
    {
        _text = text;
        _button = button;
        RectClipContent = true;
        HorizontalExpand = true;
        AddChild(text);
        AddChild(button);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _button.Measure(availableSize);
        var button = _button.DesiredSize;

        _text.Measure(new Vector2(availableSize.X, float.PositiveInfinity));
        var text = _text.DesiredSize;

        return new Vector2(Math.Min(availableSize.X, Math.Max(text.X, button.X)), text.Y + Gap + button.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var text = _text.DesiredSize;
        var button = _button.DesiredSize;

        _text.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(finalSize.X, text.Y)));
        _button.Arrange(UIBox2.FromDimensions(new Vector2(0f, text.Y + Gap), new Vector2(Math.Min(button.X, finalSize.X), button.Y)));

        return finalSize;
    }
}
