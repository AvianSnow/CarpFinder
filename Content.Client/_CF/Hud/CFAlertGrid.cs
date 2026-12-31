using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>
/// The body's alerts (hunger, thirst, sleep, temperature, ...) in a grid. Beside the game it is two wide, and wider when
/// there are more than the screen has room for below it, so none is ever out of sight. In a side bar it is as wide as
/// the bar.
/// </summary>
public sealed class CFAlertGrid : Container
{
    public const float Cell = 64f;

    /// <summary>The columns beside the game, while they are enough.</summary>
    public const int LeastColumns = 2;

    private int _columns = LeastColumns;

    /// <summary>As many columns as the width holds, for a side bar.</summary>
    public bool FillWidth;

    /// <summary>How many columns it takes to show this many alerts in this much height.</summary>
    public static int ColumnsFor(int alerts, float room)
    {
        var rows = Math.Max(1, (int) MathF.Floor(room / Cell));
        return Math.Max(LeastColumns, (alerts + rows - 1) / rows);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (FillWidth || Root is not { } root)
            return;

        var columns = ColumnsFor(ChildCount, root.Height - GlobalPosition.Y);
        if (columns == _columns)
            return;

        _columns = columns;
        InvalidateMeasure();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Vector2(Cell, Cell));

        if (FillWidth && float.IsFinite(availableSize.X))
            _columns = Math.Max(1, (int) MathF.Floor(availableSize.X / Cell));

        var rows = (ChildCount + _columns - 1) / _columns;
        return new Vector2(Math.Min(ChildCount, _columns) * Cell, rows * Cell);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        for (var i = 0; i < ChildCount; i++)
            GetChild(i).Arrange(UIBox2.FromDimensions(i % _columns * Cell, i / _columns * Cell, Cell, Cell));

        return finalSize;
    }
}
