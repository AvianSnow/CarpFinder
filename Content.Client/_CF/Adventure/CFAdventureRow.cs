using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Adventure;

/// <summary>
/// One line of the airship navigator: the adventure's text on the left and its button on the right.
/// The button is measured first and always gets its full size; the text has what is left, and wraps or is cut off.
/// A horizontal BoxContainer does it the other way round: it measures children in order, so a long description
/// took the whole width and the button was squeezed to nothing.
/// </summary>
public sealed class CFAdventureRow : Control
{
    private const float Gap = 6f;

    private readonly Control _text;
    private readonly Control _button;

    public CFAdventureRow(Control text, Control button)
    {
        _text = text;
        _button = button;
        RectClipContent = true;
        AddChild(text);
        AddChild(button);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _button.Measure(availableSize);
        var button = _button.DesiredSize;

        var textWidth = Math.Max(0f, availableSize.X - button.X - Gap);
        _text.Measure(new Vector2(textWidth, availableSize.Y));
        var text = _text.DesiredSize;

        return new Vector2(Math.Min(availableSize.X, text.X + Gap + button.X), Math.Max(text.Y, button.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var button = _button.DesiredSize;
        var buttonWidth = Math.Min(button.X, finalSize.X);
        var textWidth = Math.Max(0f, finalSize.X - buttonWidth - Gap);

        _text.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(textWidth, finalSize.Y)));
        var top = Math.Max(0f, (finalSize.Y - button.Y) / 2f);
        _button.Arrange(UIBox2.FromDimensions(new Vector2(finalSize.X - buttonWidth, top), new Vector2(buttonWidth, button.Y)));

        return finalSize;
    }
}
