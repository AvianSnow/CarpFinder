using Content.Shared.Actions.Components;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>
/// The Spells tab's spellshape buttons: one toggle for each spellshape the character has, green while it is on and grey
/// otherwise. A character with no spellshape has no row. A new spellshape action shows here by itself.
/// </summary>
public sealed class CFSpellshapeRow : BoxContainer
{
    private const string Suffix = " Spell";

    private static readonly Color On = new(46, 120, 52);
    private static readonly Color Off = new(72, 72, 80);

    private readonly Dictionary<string, Button> _buttons = new();
    private string _shown = string.Empty;

    /// <summary>What holds the buttons: this row, or a wrapping one in a side bar.</summary>
    private Container _row;

    /// <summary>A button was clicked: the spellshape's action, and whether it was on.</summary>
    public event Action<EntityUid, bool>? Pressed;

    public CFSpellshapeRow()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 4;
        Visible = false;
        _row = this;
    }

    /// <summary>The buttons go on as many rows as the width needs. Called before there are any.</summary>
    public void Wrap()
    {
        AddChild(_row = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true });
    }

    /// <summary>"Reach Spell" is "Reach" on its button. Any other name is kept whole.</summary>
    public static string ShortName(string name)
    {
        return name.EndsWith(Suffix, StringComparison.Ordinal) && name.Length > Suffix.Length
            ? name[..^Suffix.Length]
            : name;
    }

    /// <param name="shapes">Each spellshape action the character has, with its prototype id, name and description.</param>
    /// <param name="active">The prototype id of the one that is on, if any.</param>
    public void Set(List<(EntityUid Action, string Prototype, string Name, string Description)> shapes, string? active)
    {
        var key = string.Join(',', shapes.ConvertAll(shape => shape.Action.ToString()));
        if (key != _shown)
        {
            _shown = key;
            _buttons.Clear();
            _row.RemoveAllChildren();
            foreach (var shape in shapes)
            {
                var button = new Button
                {
                    Text = ShortName(shape.Name),
                    ToolTip = $"{shape.Name}\n{shape.Description}",
                    ToggleMode = true,
                    MinHeight = 22f,
                    MinWidth = 64f,
                };
                var chosen = shape;
                button.OnPressed += _ => Pressed?.Invoke(chosen.Action, _active == chosen.Prototype);
                _buttons[shape.Prototype] = button;
                _row.AddChild(button);
            }

            Visible = shapes.Count > 0;
        }

        _active = active;
        foreach (var (prototype, button) in _buttons)
        {
            var on = prototype == active;
            button.Pressed = on;
            button.StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = on ? On : Off,
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 2,
                ContentMarginBottomOverride = 2,
            };
        }
    }

    private string? _active;
}
