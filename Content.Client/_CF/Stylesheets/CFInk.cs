using System.Diagnostics.CodeAnalysis;
using Content.Client.CF.Hud;
using Content.Client.Stylesheets.Colorspace;
using Robust.Client.Graphics;

namespace Content.Client.CF.Stylesheets;

/// <summary>
/// Colours on a window that code picks itself. They are chosen for dark windows: on a light theme, such as Journal,
/// each is a darker shade of the same colour, so it can still be read. <see cref="CFInkUiController"/> changes what is
/// already on a window when the theme does.
/// </summary>
public static class CFInk
{
    /// <summary>The lightest a word on a light page may be, in OkLab.</summary>
    private const float Lightest = 0.47f;

    /// <summary>Guards the lists below: integration tests run several clients at once in one process.</summary>
    private static readonly object Guard = new();

    /// <summary>Each colour asked for, by what it is on the other kind of theme.</summary>
    private static readonly Dictionary<Color, Color> ToLight = new();
    private static readonly Dictionary<Color, Color> ToDark = new();

    private static readonly List<(WeakReference<StyleBoxFlat> Box, Color Fill, Color? Border)> Boxes = new();

    public static Color Gold => On("#EDC784");
    public static Color Heading => On("#E6C15A");
    public static Color Amber => On("#E8A060");
    public static Color Quiet => On("#A9A9A9");
    public static Color Mint => On("#A4D5C1");
    public static Color Rose => On("#DF9A8B");
    public static Color Alarm => On("#D9534F");
    public static Color Bright => On("#FFFFFF");

    private static bool OnLight => CFHudPalette.WindowTheme?.Proto.Light == true;

    public static Color On(string hex)
    {
        return On(Color.FromHex(hex));
    }

    public static Color On(Color color)
    {
        lock (Guard)
        {
            if (!ToLight.TryGetValue(color, out var light))
            {
                var lab = color.LabFromSrgb();
                lab.X = Math.Min(lab.X, Lightest);
                light = lab.LabToSrgb();
                ToLight[color] = light;
                ToDark[light] = color;
            }

            return OnLight ? light : color;
        }
    }

    /// <summary>The colour a word written on the other kind of theme should have now, if it is one of ours.</summary>
    public static bool TryTurn(Color color, [NotNullWhen(true)] out Color? now)
    {
        lock (Guard)
        {
            now = (OnLight ? ToLight : ToDark).TryGetValue(color, out var other) ? other : null;
            return now != null;
        }
    }

    /// <summary>A plain fill behind words, dark unless the theme is light.</summary>
    public static StyleBoxFlat Fill(string fill)
    {
        return Keep(new StyleBoxFlat(), Color.FromHex(fill), null);
    }

    /// <summary>
    /// A dark panel with its border. On a light theme or one with a skin it takes that theme's colours.
    /// </summary>
    public static StyleBoxFlat Panel(string fill, string border, float thickness = 1)
    {
        var box = new StyleBoxFlat { BorderThickness = new Thickness(thickness) };
        return Keep(box, Color.FromHex(fill), Color.FromHex(border));
    }

    private static StyleBoxFlat Keep(StyleBoxFlat box, Color fill, Color? border)
    {
        // Windows make new boxes each time they are filled, so the list drops the ones that are gone.
        lock (Guard)
        {
            if (Boxes.Count % 256 == 255)
                Boxes.RemoveAll(entry => !entry.Box.TryGetTarget(out _));

            Boxes.Add((new WeakReference<StyleBoxFlat>(box), fill, border));
        }

        Paint(box, fill, border);
        return box;
    }

    private static void Paint(StyleBoxFlat box, Color fill, Color? border)
    {
        var proto = CFHudPalette.WindowTheme?.Proto;
        box.BackgroundColor = CFHudPalette.FadeInner(proto switch
        {
            { Light: true } => proto.SurfaceRaised,
            { Skin: not null } when border != null => proto.Background,
            _ => fill,
        });
        if (border is { } edge)
            box.BorderColor = proto is { Light: true } or { Skin: not null } ? proto.Border : edge;
    }

    /// <summary>Paints every box still in use in the theme's colours.</summary>
    public static void RepaintBoxes()
    {
        lock (Guard)
        {
            Boxes.RemoveAll(entry => !entry.Box.TryGetTarget(out _));
            foreach (var (reference, fill, border) in Boxes)
            {
                if (reference.TryGetTarget(out var box))
                    Paint(box, fill, border);
            }
        }
    }
}
