using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Hud;

/// <summary>Where fixed-size slots go in a section of the deck, and how many pages they need.</summary>
public static class CFDeckLayout
{
    public const float Slot = 64f;
    public const float Separation = 2f;
    private const float Rounding = 2f;

    /// <summary>The columns of the whole deck.</summary>
    public const int TotalColumns = 10;

    public const int MaxRows = 4;

    public static float Width(int columns)
    {
        return columns * Slot + (columns - 1) * Separation;
    }

    public static float Height(int rows)
    {
        return rows * Slot + (rows - 1) * Separation;
    }

    /// <summary>
    /// How many slots fit in a row this wide, or a column this high. A UI scale such as 75% rounds sizes to whole pixels,
    /// so room that is a hair short still counts.
    /// </summary>
    public static int Fit(float room)
    {
        return Math.Max(1, (int) MathF.Floor((room + Separation + Rounding) / (Slot + Separation)));
    }

    /// <summary>At least one page, even with nothing to show.</summary>
    public static int PageCount(int slots, int columns, int rows)
    {
        var perPage = Math.Max(1, columns * rows);
        return Math.Max(1, (slots + perPage - 1) / perPage);
    }

    /// <summary>The columns and rows of slots that run down first, in this much height, and then start another column.</summary>
    public static (int Columns, int Rows) Down(int slots, float height)
    {
        var rows = Math.Clamp(slots, 1, Fit(height));
        return (PageCount(slots, 1, rows), rows);
    }

    /// <summary>A slot's column and row, or null when it is on another page.</summary>
    public static (int Column, int Row)? Position(int index, int columns, int rows, int page)
    {
        var perPage = Math.Max(1, columns * rows);
        if (index / perPage != page)
            return null;

        var local = index % perPage;
        return (local % columns, local / columns);
    }

    /// <summary>Arranges a control's children as slots. Those on other pages go outside it, where it clips them.</summary>
    public static void Arrange(Control parent, int columns, int rows, int page)
    {
        for (var i = 0; i < parent.ChildCount; i++)
        {
            var place = Position(i, columns, rows, page);
            var at = place is { } found
                ? new Vector2(found.Column * (Slot + Separation), found.Row * (Slot + Separation))
                : new Vector2(-2f * Slot, -2f * Slot);
            parent.GetChild(i).Arrange(UIBox2.FromDimensions(at.X, at.Y, Slot, Slot));
        }
    }

    /// <summary>Arranges the first <paramref name="slots"/> children down and then across, and the rest out of sight.</summary>
    public static void ArrangeDown(Control parent, int slots, int rows)
    {
        for (var i = 0; i < parent.ChildCount; i++)
        {
            var at = i < slots
                ? new Vector2(i / rows * (Slot + Separation), i % rows * (Slot + Separation))
                : new Vector2(-2f * Slot, -2f * Slot);
            parent.GetChild(i).Arrange(UIBox2.FromDimensions(at.X, at.Y, Slot, Slot));
        }
    }
}
