using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.Stylesheets.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.CF.Stylesheets.Sheetlets;

/// <summary>
/// The colours of our radial wheels' slices: the action wheel's groups (<c>CFRadialMenu</c>), and the wheels that
/// ask for a spell's mode, rank or bolts. Upstream took the colour fields off radial options in favour of style
/// classes, so each colour is a class. They stay fixed whatever the theme, because each colour stands for a group.
/// </summary>
[CFSheetlet]
public sealed class CFRadialSheetlet : Sheetlet<NanotrasenStylesheet>
{
    public const string Action = "CFRadialAction";
    public const string Free = "CFRadialFree";
    public const string Cantrip = "CFRadialCantrip";
    public const string Spell = "CFRadialSpell";
    public const string Back = "CFRadialBack";
    public const string Mode = "CFRadialMode";

    public override StyleRule[] GetRules(NanotrasenStylesheet sheet, object config)
    {
        return
        [
            ..Slice(Action, new Color(46, 120, 52, 190), new Color(96, 176, 88, 220)),
            ..Slice(Free, new Color(22, 22, 24, 210), new Color(78, 78, 84, 230)),
            ..Slice(Cantrip, new Color(64, 48, 120, 200), new Color(140, 110, 210, 230)),
            ..Slice(Spell, new Color(36, 72, 140, 190), new Color(90, 150, 210, 220)),
            ..Slice(Back, new Color(48, 48, 54, 200), new Color(90, 90, 98, 230)),
            ..Slice(Mode, new Color(72, 48, 120, 190), new Color(140, 110, 190, 220)),
        ];
    }

    private static StyleRule[] Slice(string styleClass, Color background, Color hovered)
    {
        return
        [
            E<RadialMenuButtonWithSector>()
                .Class(styleClass)
                .Prop(RadialMenuButtonWithSector.StylePropertyBackgroundColor, background),
            E<RadialMenuButtonWithSector>()
                .Class(styleClass)
                .PseudoHovered()
                .Prop(RadialMenuButtonWithSector.StylePropertyBackgroundColor, hovered),
        ];
    }
}
