using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>
/// The Rack's list over its hotbar. The list is as high as it wants to be, but leaves the hotbar its least height, and the
/// hotbar has all that is left. With no hotbar on show the list has everything.
/// </summary>
public sealed class CFDeckSplit : Container
{
    private const float Gap = 6f;

    private readonly Control _list;
    private readonly Control _hotbar;
    private readonly Func<float> _wanted;
    private float _used;

    /// <param name="wanted">How high the list would be without scrolling.</param>
    public CFDeckSplit(Control list, Control hotbar, Func<float> wanted)
    {
        _list = list;
        _hotbar = hotbar;
        _wanted = wanted;
        HorizontalExpand = true;
        VerticalExpand = true;
        AddChild(list);
        AddChild(hotbar);
    }

    /// <summary>What a scrolled list holds does not change what it measures, so its height is looked at again here.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_used.Equals(_wanted()))
            InvalidateArrange();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = Vector2.Zero;
        foreach (var child in Children)
        {
            child.Measure(availableSize);
            if (child.Visible)
                size = new Vector2(Math.Max(size.X, child.DesiredSize.X), size.Y + child.DesiredSize.Y + Gap);
        }

        return size;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _used = _wanted();
        var height = finalSize.Y;
        if (_hotbar.Visible)
        {
            height = Math.Clamp(_used, _list.DesiredSize.Y, Math.Max(_list.DesiredSize.Y, finalSize.Y - _hotbar.DesiredSize.Y - Gap));
            _hotbar.Arrange(UIBox2.FromDimensions(0f, height + Gap, finalSize.X, Math.Max(0f, finalSize.Y - height - Gap)));
        }

        _list.Arrange(UIBox2.FromDimensions(0f, 0f, finalSize.X, height));
        return finalSize;
    }
}
