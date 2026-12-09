using System.Text;
using Content.Shared.CF;
using Robust.Shared.Configuration;

namespace Content.Client.CF.UserInterface.ColorPicker;

/// <summary>
/// The colours a player saved in the colour picker's grid. They are kept in a client setting
/// (<see cref="CFCVars.ColorPickerSaved"/>), so every picker shows the same grid and it is still there next time.
/// </summary>
/// <remarks>
/// Starlight's picker keeps a palette of recent colours for the session, filled as pickers are used.
/// Ours is only what the player saves, and it is kept.
/// </remarks>
public static class CFSavedColors
{
    public const int Capacity = 32;

    public static Color?[] Read(IConfigurationManager cfg)
    {
        return Parse(cfg.GetCVar(CFCVars.ColorPickerSaved));
    }

    /// <summary>
    /// Saves a colour in a slot, or empties the slot with null.
    /// </summary>
    public static void Set(IConfigurationManager cfg, int slot, Color? color)
    {
        if (slot < 0 || slot >= Capacity)
            return;

        var slots = Read(cfg);
        // Alpha is not picked, so it is not saved.
        slots[slot] = color?.WithAlpha(1f);
        cfg.SetCVar(CFCVars.ColorPickerSaved, Format(slots));
        cfg.SaveToFile();
    }

    /// <summary>
    /// Reads the setting. Anything that is not a colour is an empty slot, and slots past the grid are dropped.
    /// </summary>
    public static Color?[] Parse(string text)
    {
        var slots = new Color?[Capacity];
        if (string.IsNullOrWhiteSpace(text))
            return slots;

        var parts = text.Split(',');
        for (var i = 0; i < parts.Length && i < Capacity; i++)
        {
            if (Color.TryFromHex(parts[i].Trim(), out var color))
                slots[i] = color.WithAlpha(1f);
        }

        return slots;
    }

    public static string Format(Color?[] slots)
    {
        // Nothing after the last saved colour, so an empty grid is an empty setting.
        var last = -1;
        for (var i = 0; i < slots.Length && i < Capacity; i++)
        {
            if (slots[i] != null)
                last = i;
        }

        var builder = new StringBuilder();
        for (var i = 0; i <= last; i++)
        {
            if (i > 0)
                builder.Append(',');

            if (slots[i] is { } color)
                builder.Append(color.ToHexNoAlpha());
        }

        return builder.ToString();
    }
}
