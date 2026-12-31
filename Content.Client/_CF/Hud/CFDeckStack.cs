using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>
/// The deck's sections one above another in a side bar. Each has a row of slots, and any further whole rows there is room
/// for go to the sections with the most slots still on another page.
/// </summary>
public sealed class CFDeckStack : Container
{
    private const float Gap = 4f;
    private const float RowHeight = CFDeckLayout.Slot + CFDeckLayout.Separation;

    private readonly List<(Control Section, Func<int> Wanted)> _sections = new();
    private int[] _shared = Array.Empty<int>();

    /// <param name="section">A column whose slots grow with it, one row high at the least.</param>
    /// <param name="wanted">How many rows would show all its slots.</param>
    public void Add(Control section, Func<int> wanted)
    {
        _sections.Add((section, wanted));
        AddChild(section);
    }

    /// <summary>Shares rows out one at a time, each to whoever lacks the most. What nobody wants goes to the last.</summary>
    public static int[] Share(IReadOnlyList<int> wanted, int extra)
    {
        var rows = new int[wanted.Count];
        Array.Fill(rows, 1);
        for (; extra > 0 && rows.Length > 0; extra--)
        {
            var most = rows.Length - 1;
            for (var i = 0; i < rows.Length; i++)
            {
                if (wanted[i] - rows[i] > Math.Max(0, wanted[most] - rows[most]))
                    most = i;
            }

            rows[most]++;
        }

        return rows;
    }

    /// <summary>A new action does not change what a section measures, so the rows are looked at again here.</summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        for (var i = 0; i < _shared.Length && i < _sections.Count; i++)
        {
            if (_shared[i] == _sections[i].Wanted())
                continue;

            InvalidateArrange();
            return;
        }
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
        _shared = _sections.ConvertAll(entry => entry.Wanted()).ToArray();
        var shown = _sections.FindAll(entry => entry.Section.Visible);
        var spare = finalSize.Y;
        foreach (var (section, _) in shown)
            spare -= section.DesiredSize.Y + Gap;

        var rows = Share(shown.ConvertAll(entry => entry.Wanted()), Math.Max(0, (int) MathF.Floor(spare / RowHeight)));
        var y = 0f;
        for (var i = 0; i < shown.Count; i++)
        {
            var height = shown[i].Section.DesiredSize.Y + (rows[i] - 1) * RowHeight;
            shown[i].Section.Arrange(UIBox2.FromDimensions(0f, y, finalSize.X, height));
            y += height + Gap;
        }

        return finalSize;
    }
}
