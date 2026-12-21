using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Robust.Shared.Random;

namespace Content.Shared.CF.Afflictions;

[RegisterComponent]
public sealed partial class CFPoisonWeaponActionComponent : Component
{
    /// <summary>One entry per dose spent. A transferred weapon still loses its old dose on preparation.</summary>
    public List<EntityUid> Coated = new();
}

public sealed partial class CFInjuryPoisonSystem
{
    [Dependency] private IRobustRandom _random = default!;

    public void Replenish(EntityUid action, CFPoisonWeaponActionComponent reserve)
    {
        foreach (var weapon in reserve.Coated)
        {
            if (TryComp(weapon, out CFWeaponCoatingComponent? coating) && coating.SimpleSource == action)
                RemComp<CFWeaponCoatingComponent>(weapon);
        }
        reserve.Coated.Clear();
    }

    [SubscribeLocalEvent]
    private void OnPoisonWeapon(Entity<CFPoisonWeaponActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (!_net.IsServer || args.Handled)
            return;

        var user = args.Performer;
        var selected = HeldWeapon(user);
        if (selected is not { } weapon)
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-need-weapon"), user, user);
            return;
        }
        if (HasComp<CFWeaponCoatingComponent>(weapon))
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-already"), user, user);
            return;
        }

        if (CompOrNull<CFModeChoiceComponent>(ent)?.Chosen == 2)
        {
            args.Handled = DrawAndCoat(user, weapon);
            return;
        }

        if (_hands.CountFreeHands(user) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-free-hand"), user, user);
            return;
        }

        var level = CompOrNull<CFCombatantComponent>(user)?.Level ?? 1;
        if (ent.Comp.Coated.Count >= level)
        {
            _popup.PopupEntity(Loc.GetString("cf-act-daily-spent"), user, user);
            return;
        }

        EnsureComp<CFWeaponCoatingComponent>(weapon).SimpleSource = ent.Owner;
        ent.Comp.Coated.Add(weapon);
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("cf-poison-reserve", ("count", level - ent.Comp.Coated.Count)), user, user);
    }

    private EntityUid? HeldWeapon(EntityUid user)
    {
        if (_hands.TryGetActiveItem(user, out var active) && ValidWeapon(active.Value))
            return active.Value;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (ValidWeapon(held))
                return held;
        }
        return null;
    }

    /// <summary>The wheel spends the action after a successful draw and application.</summary>
    private bool DrawAndCoat(EntityUid user, EntityUid weapon)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp(held, out CFInjuryPoisonComponent? dose))
                return Coat(user, (held, dose), weapon, 0);
        }

        if (_hands.CountFreeHands(user) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-free-hand"), user, user);
            return false;
        }

        var items = EntityManager.System<CFQuickItemSystem>();
        var carried = new List<EntityUid>();
        items.Carried(user, carried);
        foreach (var item in carried)
        {
            if (TryComp(item, out CFInjuryPoisonComponent? dose) && items.TryDraw(user, item))
                return Coat(user, (item, dose), weapon, 0);
        }

        _popup.PopupEntity(Loc.GetString("cf-poison-no-dose"), user, user);
        return false;
    }
}
