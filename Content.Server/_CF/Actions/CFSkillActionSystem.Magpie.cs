using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    // Players steer both Strides themselves. Reserve one specific loose item without locking it to the player.
    [SubscribeLocalEvent]
    private void OnMagpie(Entity<CFMagpieSnatchComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        var item = args.Target;
        if (args.Handled || !CanStride(user) || !LooseItem(item) || !_hands.CanPickupAnyHand(user, item)
            || CompOrNull<CFSkillActionsComponent>(user)?.SnatchTarget != null)
            return;

        var feet = Comp<CFCombatantComponent>(user).SpeedFeet * 2;
        var reach = EntityManager.System<CFSizeSystem>().ReachTo(user, item, 5);
        var range = reach + feet / CFMelee.FeetPerTile;
        if (feet <= 0 || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, item, range))
            return;

        var skills = EnsureComp<CFSkillActionsComponent>(user);
        skills.SnatchTarget = item;
        skills.SnatchFeet = feet;
        skills.SnatchUntil = _timing.CurTime + TimeSpan.FromSeconds(6);
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("cf-magpie-run", ("item", item)), user, user);
    }

    private bool LooseItem(EntityUid item)
    {
        if (TerminatingOrDeleted(item) || !HasComp<ItemComponent>(item) || HasComp<VirtualItemComponent>(item))
            return false;

        var transform = Transform(item);
        return !transform.Anchored && (transform.ParentUid == transform.GridUid || transform.ParentUid == transform.MapUid);
    }

    [SubscribeLocalEvent]
    private void OnSnatchMovement(Entity<CFSkillActionsComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.SnatchTarget == null || args.OnlyRotation)
            return;

        ent.Comp.SnatchFeet = args.ParentChanged ? -1f : ent.Comp.SnatchFeet
            - (args.NewPosition.Position - args.OldPosition.Position).Length() * CFMelee.FeetPerTile;
    }

    private void UpdateSnatch(EntityUid user, CFSkillActionsComponent skills, EntityUid item)
    {
        if (skills.SnatchFeet >= -0.001f && skills.SnatchUntil > _timing.CurTime && CanStride(user)
            && LooseItem(item) && _hands.CanPickupAnyHand(user, item))
        {
            if (!EntityManager.System<CFSizeSystem>().InReach(user, item, 5)
                || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, item))
                return;

            skills.SnatchTarget = null;
            if (EntityManager.System<ActionBlockerSystem>().CanInteract(user, item)
                && !_conditions.DisruptsManipulation(user) && _hands.TryPickupAnyHand(user, item))
                return;
        }

        skills.SnatchTarget = null;
        _popup.PopupEntity(Loc.GetString("cf-magpie-ended"), user, user);
    }
}
