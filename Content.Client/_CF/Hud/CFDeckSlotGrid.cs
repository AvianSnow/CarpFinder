using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Hud;

/// <summary>A page of fixed-size slots, for one section of the deck.</summary>
public sealed class CFDeckSlotGrid : Control
{
    private int _columns = 1;
    private int _rows = 1;
    private int _page;

    public CFDeckSlotGrid()
    {
        RectClipContent = true;
    }

    /// <summary>As many slots as there is room for, and never less than one row. For a side bar.</summary>
    public bool Fill;

    public int SlotColumns
    {
        get => _columns;
        set
        {
            _columns = Math.Max(1, value);
            InvalidateMeasure();
        }
    }

    public int SlotRows
    {
        get => _rows;
        set
        {
            _rows = Math.Max(1, value);
            InvalidateMeasure();
        }
    }

    public int Page
    {
        get => _page;
        set
        {
            if (_page == value)
                return;

            _page = value;
            InvalidateArrange();
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Vector2(CFDeckLayout.Slot, CFDeckLayout.Slot));

        if (Fill && float.IsFinite(availableSize.X))
            return new Vector2(CFDeckLayout.Width(CFDeckLayout.Fit(availableSize.X)), CFDeckLayout.Height(1));

        return new Vector2(CFDeckLayout.Width(_columns), CFDeckLayout.Height(_rows));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (Fill)
        {
            _columns = CFDeckLayout.Fit(finalSize.X);
            _rows = CFDeckLayout.Fit(finalSize.Y);
        }

        CFDeckLayout.Arrange(this, _columns, _rows, _page);
        return finalSize;
    }
}
