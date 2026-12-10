// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its UI themes.
using Content.Client.CF.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Content.Client.Stylesheets.SheetletConfigs;

// ReSharper disable once CheckNamespace
namespace Content.Client.Stylesheets.Stylesheets;

public partial class NanotrasenStylesheet : IButtonConfig
{
    public CFStyleTheme? Theme => Config as CFStyleTheme;

    ColorPalette IButtonConfig.ButtonPalette => Theme?.Primary
        ?? PrimaryPalette with { PressedElement = PositivePalette.PressedElement };
}
