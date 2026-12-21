using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Charges.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Afflictions;

[RegisterComponent]
public sealed partial class CFToxicologistCoatActionComponent : Component;

public sealed partial class CFInjuryPoisonSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;

    [SubscribeLocalEvent]
    private void OnToxicologist(Entity<CFToxicologistCoatActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (!_net.IsServer || args.Handled || CompOrNull<CFCombatOptionsComponent>(args.Performer)?.ToxicologistField != true)
            return;

        var user = args.Performer;
        var weapon = HeldWeapon(user);
        if (weapon == null)
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-need-weapon"), user, user);
            return;
        }
        if (HasComp<CFWeaponCoatingComponent>(weapon))
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-already"), user, user);
            return;
        }

        var mode = CompOrNull<CFModeChoiceComponent>(ent)?.Chosen ?? 0;
        if (mode == 1)
        {
            args.Handled = DrawAndCoat(user, weapon.Value);
            return;
        }

        if (mode is not (2 or 3) || !TryComp(user, out CFCombatantComponent? combat))
            return;

        if (_hands.CountFreeHands(user) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-free-hand"), user, user);
            return;
        }

        if (mode == 2 && (EntityManager.System<CFQuickAlchemySystem>().VialAction(user) is not { } vials
            || !EntityManager.System<SharedChargesSystem>().TryUseCharge(vials)))
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-vials-empty"), user, user);
            return;
        }

        var coating = EnsureComp<CFWeaponCoatingComponent>(weapon.Value);
        coating.Toxicologist = true;
        if (mode == 2)
        {
            coating.Affliction = "GiantCentipedeVenom";
            if (combat.Level >= 5)
                coating.InfusedDc = CFCasting.ClassDc(_prototypes, combat, CompOrNull<CFAbilityScoreComponent>(user)).Dc;
            coating.Expires = _timing.CurTime + TimeSpan.FromMinutes(10);
        }
        else
        {
            coating.VialDice = combat.Level >= CFQuickAlchemySystem.SecondDieLevel ? 2 : 1;
            coating.Expires = _timing.CurTime + TimeSpan.FromSeconds(6);
        }

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("cf-poison-coated"), user, user);
    }

    private bool UseAcid(EntityUid target)
    {
        return CompOrNull<CFConditionImmunityComponent>(target)?.Traits.Contains("Poison") == true
            || _bonuses.ModifyDamage(target, "Acid", 100) > _bonuses.ModifyDamage(target, "Poison", 100);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFWeaponCoatingComponent>();
        while (query.MoveNext(out var uid, out var coating))
        {
            if (coating.Expires != TimeSpan.Zero && coating.Expires <= now)
                RemCompDeferred<CFWeaponCoatingComponent>(uid);
        }
    }
}
