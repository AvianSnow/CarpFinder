using System.Linq;
using Content.Client.CF.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>One word or two about what is happening to the player. Good ones are green and bad ones red.</summary>
public readonly record struct CFHudStatus(string Text, bool Good);

/// <summary>Colors the HUD and character sheet share for a bonus and a penalty.</summary>
public static class CFHudColors
{
    public static Color Good => CFInk.On(new Color(96, 220, 96));
    public static Color Bad => CFInk.On(new Color(232, 84, 76));

    /// <summary>Null keeps the control's normal color.</summary>
    public static Color? ForBonus(int bonus)
    {
        return bonus > 0 ? Good : bonus < 0 ? Bad : null;
    }
}

/// <summary>
/// The row of conditions above the deck and hit point bars. It keeps its height while empty, because the screen moves open bags
/// whenever the HUD changes height.
/// </summary>
public sealed class CFStatusList : PanelContainer
{
    private const int Columns = 4;

    private readonly StyleBoxFlat _backdrop = new()
    {
        BackgroundColor = CFHudPalette.Backdrop,
        ContentMarginLeftOverride = 6,
        ContentMarginRightOverride = 6,
    };

    private static readonly StyleBoxEmpty Nothing = new();

    private Container _grid = new GridContainer
    {
        Columns = Columns,
        HSeparationOverride = 12,
        VSeparationOverride = 0,
    };

    private string? _shown;

    /// <summary>On a theme with a skin each condition has a little panel of its own.</summary>
    private bool _chips;

    public CFStatusList()
    {
        MinHeight = 22f;
        PanelOverride = Nothing;
        AddChild(_grid);
    }

    /// <summary>The conditions go on as many rows as the width needs, for a side bar.</summary>
    public void Wrap()
    {
        RemoveChild(_grid);
        AddChild(_grid = new WrapContainer());
        ApplyTheme();
    }

    /// <summary>
    /// Takes the backdrop colour of the UI theme again.
    /// </summary>
    public void ApplyTheme()
    {
        _backdrop.BackgroundColor = CFHudPalette.Backdrop;
        _chips = CFHudPalette.Skin != null;
        MinHeight = _chips ? 30f : 22f;
        if (_grid is GridContainer grid)
        {
            grid.HSeparationOverride = _chips ? 3 : 12;
            grid.VSeparationOverride = _chips ? 3 : 0;
        }
        else if (_grid is WrapContainer wrap)
        {
            wrap.SeparationOverride = _chips ? 3 : 12;
            wrap.CrossSeparationOverride = _chips ? 3 : 0;
        }

        // Written again in the new colours the next time they are read.
        _shown = null;
        _grid.RemoveAllChildren();
        PanelOverride = Nothing;
    }

    public void Set(List<CFHudStatus> statuses)
    {
        var key = string.Join('|', statuses.Select(status => $"{status.Text}:{status.Good}"));
        if (key == _shown)
            return;

        _shown = key;
        _grid.RemoveAllChildren();
        if (statuses.Count == 0 && _grid is WrapContainer)
        {
            _grid.AddChild(new Label
            {
                Text = Loc.GetString("cf-hud-side-no-conditions"),
                StyleClasses = { "LabelSubText" },
                Margin = new Thickness(2, 6, 0, 0),
            });
        }

        foreach (var status in statuses)
        {
            var label = new Label
            {
                Text = status.Text,
                FontColorOverride = status.Good ? CFHudColors.Good : CFHudColors.Bad,
            };
            if (!_chips)
            {
                _grid.AddChild(label);
                continue;
            }

            _grid.AddChild(new PanelContainer { PanelOverride = CFHudPalette.Small(), Children = { label } });
        }

        PanelOverride = statuses.Count > 0 && !_chips ? _backdrop : Nothing;
    }
}
