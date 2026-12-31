using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Items;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    private bool DeftReady(EntityUid user)
    {
        return TryComp(user, out CFExemplarComponent? spark) &&
            spark.Epithet == CFEpithet.Deft && spark.DeftUntil > _timing.CurTime;
    }

    private bool SpendSleight(EntityUid user)
    {
        if (!DeftReady(user))
            return _actions.TrySpendActions(user, 1, stealthy: true);

        Comp<CFExemplarComponent>(user).DeftUntil = TimeSpan.Zero;
        return true;
    }

    private bool CanReachPockets(EntityUid user, EntityUid target)
    {
        return user != target && HasComp<CFAbilityScoreComponent>(user)
            && HasComp<CFCombatantComponent>(user) && HasComp<CFCombatantComponent>(target)
            && _mobState.IsAlive(user) && _mobState.IsAlive(target) && !_conditions.Incapacitated(user)
            && !_conditions.Has(user, CFConditionKind.Restrained)
            && !_conditions.CannotActHostile(user) && !_conditions.IsCharmedAgainst(user, target)
            && _factions.CanHarm(user, target)
            && EntityManager.System<ActionBlockerSystem>().CanInteract(user, target)
            && EntityManager.System<CFSizeSystem>().InReach(user, target, 5)
            && EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, target);
    }

    private void AddPocketVerbs(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? options) || !CanReachPockets(user, target))
            return;

        if (options.Mug)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-mug"),
                Act = () => TryMug(user, target),
            });
        }

        if (!options.PlantEvidence || !_hands.TryGetActiveItem(user, out var item)
            || PocketFor(user, target, item.Value) == null)
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-plant-evidence", ("item", item.Value)),
            Act = () => TryPlant(user, target, item.Value),
        });
        if (options.AnyWeaponSneak && _hands.CountFreeHands(user) > 0)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-plant-shove", ("item", item.Value)),
                Act = () => TryPlant(user, target, item.Value, shove: true),
            });
        }
    }

    private string? PocketFor(EntityUid user, EntityUid target, EntityUid item)
    {
        if (!HasComp<ItemComponent>(item) || HasComp<VirtualItemComponent>(item)
            || !_hands.CanDrop(user, item)
            || EntityManager.System<CFEncumbranceSystem>().ItemAndContentsTenths(item) > 1)
            return null;

        foreach (var slot in Pockets)
        {
            if (!_inventory.TryGetSlotEntity(target, slot, out _)
                && _inventory.CanEquip(user, target, item, slot, out _))
                return slot;
        }

        return null;
    }

    public bool TryPlant(EntityUid user, EntityUid target, EntityUid item, bool shove = false)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? options) || !options.PlantEvidence
            || !CanReachPockets(user, target) || !_hands.TryGetActiveItem(user, out var held)
            || held != item || PocketFor(user, target, item) is not { } slot)
            return false;

        bool Plant()
        {
            if (_conditions.DisruptsManipulation(user) || !_hands.IsHolding(user, item))
                return false;
            var degree = _conditions.RollSkillAgainst(user, "Thievery", CFAbility.Dexterity,
                _conditions.PerceptionDc(target), out _, against: target);
            if (!degree.IsSuccess())
            {
                _popup.PopupEntity(Loc.GetString("cf-plant-noticed", ("user", user)), target, target);
                _popup.PopupEntity(Loc.GetString("cf-plant-failed"), user, user);
                return false;
            }

            if (!_inventory.TryEquip(user, target, item, slot, silent: true))
                return false;
            _popup.PopupEntity(Loc.GetString("cf-plant-done", ("item", item)), user, user);
            return true;
        }

        if (!shove)
            return _actions.TrySpendActions(user, 1, stealthy: true) && Plant();

        if (!options.AnyWeaponSneak)
            return false;

        var planted = false;
        EntityManager.System<CFManeuverSystem>().TryManeuver(user, target, () => planted = Plant());
        return planted;
    }

    /// <summary>A normal melee Strike. Only actual sneak damage permits the follow-up, including on a critical hit.</summary>
    public bool TryMug(EntityUid user, EntityUid target)
    {
        var strikes = EntityManager.System<CFStrikeSystem>();
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Mug != true || !CanReachPockets(user, target)
            || EntityManager.System<CFStealthSystem>().Detection(target, user) == CFDetection.Undetected
            || !strikes.TryMeleeWeapon(user, out var stats, out var weapon) || !_actions.TrySpendActions(user, 2))
            return false;

        return strikes.PerformStrike(user, target, stats, weapon, melee: true, onSneakHit: struck =>
        {
            if (CanReachPockets(user, struck))
                ResolveSteal(user, struck);
        });
    }
}
