using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Shop;

/// <summary>Reserve the fixed cells before wrapping the description at its share of the row.</summary>
internal sealed class CFShopRow : BoxContainer
{
    private const int Gap = 8;
    private readonly Control _name;
    private readonly Control _description;

    public CFShopRow(Control icon, Control name, Control description, Control[] columns)
    {
        _name = name;
        _description = description;
        Orientation = LayoutOrientation.Horizontal;
        HorizontalExpand = true;
        RectClipContent = true;
        Margin = new Thickness(4);
        SeparationOverride = Gap;

        AddChild(icon);
        AddChild(name);
        AddChild(description);
        foreach (var column in columns)
            AddChild(column);

        foreach (var cell in Children)
            cell.VerticalAlignment = VAlignment.Top;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        // BoxContainer normally measures left to right, letting long text claim the Buy button's space.
        var fixedWidth = Gap * (ChildCount - 1f);
        var height = 0f;
        foreach (var cell in Children)
        {
            if (cell == _description)
                continue;

            cell.Measure(availableSize);
            height = Math.Max(height, cell.DesiredSize.Y);
            if (cell != _name)
                fixedWidth += cell.DesiredSize.X;
        }

        // Match BoxContainer's stretch allocation, including the name's minimum width.
        var flexible = Math.Max(0, availableSize.X - fixedWidth);
        var totalRatio = _name.SizeFlagsStretchRatio + _description.SizeFlagsStretchRatio;
        var share = flexible * _description.SizeFlagsStretchRatio / totalRatio;
        var width = Math.Min(share, Math.Max(0, flexible - _name.DesiredSize.X));
        _description.Measure(new Vector2(width, availableSize.Y));
        return new Vector2(fixedWidth + _name.DesiredSize.X + _description.DesiredSize.X,
            Math.Max(height, _description.DesiredSize.Y));
    }
}
