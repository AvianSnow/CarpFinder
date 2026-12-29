using Robust.Client.Graphics;

namespace Content.Client.CF.Stylesheets;

/// <summary>A picture frame with an empty middle, drawn over a plain colour.</summary>
public sealed class CFFramedBox : StyleBox
{
    private readonly StyleBoxTexture _frame;
    private readonly Color _fill;
    private readonly float _inset;

    public CFFramedBox(StyleBoxTexture frame, Color fill, float inset)
    {
        _frame = frame;
        _fill = fill;
        _inset = inset;
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        var inset = _inset * uiScale;
        if (box.Width > inset * 2 && box.Height > inset * 2)
            handle.DrawRect(new UIBox2(box.Left + inset, box.Top + inset, box.Right - inset, box.Bottom - inset), _fill);

        _frame.Draw(handle, box, uiScale);
    }

    protected override float GetDefaultContentMargin(Margin margin)
    {
        return _frame.GetContentMargin(margin);
    }
}
