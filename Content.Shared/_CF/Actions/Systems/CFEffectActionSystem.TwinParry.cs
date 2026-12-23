using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.Hands;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFTwinParryComponent : Component;

public sealed partial class CFTwinParryEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
        => entities.System<CFEffectActionSystem>().TwinParry(args.User);
}

public sealed partial class CFEffectActionSystem
{
    private const string TwinParrySource = "CFActTwinParry";

    private int TwinParryBonus(EntityUid user)
    {
        var weapons = EntityManager.System<CFStanceSystem>().InHaftStance(user) ? 1 : 0;
        var bonus = 1;
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (!HasComp<CFMeleeWeaponComponent>(item)
                || (CompOrNull<CFWeaponComponent>(item)?.Hands == CFWeaponHands.Two || HasComp<MeleeRequiresWieldComponent>(item))
                && CompOrNull<WieldableComponent>(item)?.Wielded != true)
                continue;

            weapons++;
            if (CompOrNull<CFTraitComponent>(item)?.HasTrait(CFRaiseHaftEffect.Parry) == true)
                bonus = 2;
        }

        return weapons >= 2 ? bonus : 0;
    }

    public void TwinParry(EntityUid user)
    {
        var bonus = TwinParryBonus(user);
        if (!_net.IsServer || bonus == 0)
            return;

        var bonuses = EntityManager.System<CFBonusSystem>();
        bonuses.RemoveBonusesFrom(user, TwinParrySource);
        EnsureComp<CFTwinParryComponent>(user);
        bonuses.AddBonus(user, CFBonusStat.ArmorClass, CFBonusType.Circumstance, bonus,
            (float) CFBonusSystem.Round.TotalSeconds, source: TwinParrySource);
    }

    public void EndTwinParry(EntityUid user)
    {
        if (!_net.IsServer || !RemComp<CFTwinParryComponent>(user))
            return;

        EntityManager.System<CFBonusSystem>().RemoveBonusesFrom(user, TwinParrySource);
    }

    [SubscribeLocalEvent]
    private void OnParryGripLost(Entity<CFTwinParryComponent> ent, ref DidUnequipHandEvent args)
    {
        if (TwinParryBonus(ent) == 0)
            EndTwinParry(ent);
    }

    [SubscribeLocalEvent]
    private void OnParryTurn(Entity<CFTwinParryComponent> ent, ref CFTurnRefilledEvent args) => EndTwinParry(ent);
}
