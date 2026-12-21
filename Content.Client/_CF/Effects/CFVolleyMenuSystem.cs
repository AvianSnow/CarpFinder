using Content.Client.CF.Stylesheets.Sheetlets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Popups;
using Robust.Shared.Maths;

namespace Content.Client.CF.Effects;

/// <summary>
/// A volley (<see cref="CFProjectileDeliveryComponent.MaxBolts"/> above 1, such as Force Barrage)
/// asks how many bolts to fire before aiming. One spell slot is spent however many you pick.
/// </summary>
public sealed partial class CFVolleyMenuSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFSpellSystem _spells = default!;

    private SimpleRadialMenu? _menu;

    /// <summary>
    /// Opens the 1 / 2 / 3 choice. Returns false when this action fires a single bolt and should aim immediately.
    /// </summary>
    public bool TryOffer(Entity<ActionComponent> action, Action begin)
    {
        if (!TryComp(action.Owner, out CFProjectileDeliveryComponent? bolts) || !bolts.IsVolley)
            return false;

        if (action.Comp.AttachedEntity is not { } user)
            return false;

        if (TryComp(action.Owner, out CFSpellComponent? spell) && !_spells.HasSlot(user, (action, spell)))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-no-slots"), user, user);
            return true;
        }

        var ready = _actions.ReadyCount(user);
        if (ready < 1)
        {
            _popup.PopupEntity(Loc.GetString("cf-action-not-enough"), user, user);
            return true;
        }

        var max = Math.Min(bolts.MaxBolts, ready);
        var options = new List<RadialMenuOptionBase>(max);
        for (var n = 1; n <= max; n++)
        {
            var count = n;
            var option = new RadialMenuActionOption<int>(picked =>
            {
                bolts.ChosenBolts = picked;
                bolts.VolleyLeft = picked;
                bolts.VolleyArmed = false;
                bolts.PayThisShot = false;
                begin();
            }, count)
            {
                Text = count.ToString(),
                ToolTip = Loc.GetString("cf-spell-bolt-choice", ("count", count)),
                Order = count,
            };
            option.AddStyleClass(CFRadialSheetlet.Spell);
            options.Add(option);
        }

        _menu?.Close();
        _menu = new SimpleRadialMenu();
        _menu.SetButtons(options);
        _menu.OpenOverMouseScreenPosition();
        return true;
    }
}
