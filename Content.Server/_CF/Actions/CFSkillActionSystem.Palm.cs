using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Items;
using Content.Shared.CF.Lighting;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Sound.Components;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    // The ordinary pickup already uses InteractionVerb on ItemComponent.
    [SubscribeLocalEvent]
    private void OnPalmVerbs(Entity<ItemComponent> item, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanPalm(user, item))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(DeftReady(user) ? "cf-deft-palm" : "cf-palm-verb"),
            Act = () => TryPalm(user, item, out _),
        });
    }

    private bool CanPalm(EntityUid user, EntityUid item)
    {
        if (!HasComp<CFCombatantComponent>(user) || !HasComp<CFAbilityScoreComponent>(user)
            || !HasComp<ItemComponent>(item) || HasComp<VirtualItemComponent>(item) || !_mobState.IsAlive(user)
            || _conditions.Incapacitated(user) || _conditions.Has(user, CFConditionKind.Restrained))
            return false;

        var xform = Transform(item);
        return !xform.Anchored && (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid)
            && EntityManager.System<CFEncumbranceSystem>().ItemAndContentsTenths(item) == 0
            && EntityManager.System<ActionBlockerSystem>().CanInteract(user, item)
            && EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, item)
            && _hands.CanPickupAnyHand(user, item);
    }

    /// <summary>Failure lets a witness notice the pickup. It never gives the item back.</summary>
    public bool TryPalm(EntityUid user, EntityUid item, out List<EntityUid> witnesses)
    {
        witnesses = new List<EntityUid>();
        if (!CanPalm(user, item) || !SpendSleight(user)
            || _conditions.DisruptsManipulation(user) || !QuietPickup(user, item))
            return false;

        var stealth = EntityManager.System<CFStealthSystem>();
        var light = EntityManager.System<CFLightSystem>();
        var interaction = EntityManager.System<SharedInteractionSystem>();
        var here = _transform.GetMapCoordinates(user);
        var observers = EntityManager.System<EntityLookupSystem>()
            .GetEntitiesInRange<CFCombatantComponent>(here, CFStealthSystem.AwarenessTiles)
            .Select(mob => mob.Owner)
            .Where(other => other != user && _mobState.IsAlive(other)
                && !_conditions.Has(other, CFConditionKind.Blinded)
                && !_conditions.Petrified(other) && !stealth.IsUnseenBy(user, other)
                && light.Obscured(user, other) != CFObscured.Hidden
                && interaction.InRangeUnobstructed(other, user, CFStealthSystem.AwarenessTiles))
            .OrderBy(other => (_transform.GetWorldPosition(other) - here.Position).LengthSquared())
            .ToList();

        var results = _conditions.RollGroupSkill(user, "Thievery", CFAbility.Dexterity,
            observers, 0, _conditions.PerceptionDc);
        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].IsSuccess())
                continue;
            witnesses.Add(observers[i]);
            _popup.PopupEntity(Loc.GetString("cf-palm-notice", ("user", user)), user, observers[i]);
        }

        _popup.PopupEntity(Loc.GetString("cf-palm-done"), user, user);
        return true;
    }

    private bool QuietPickup(EntityUid user, EntityUid item)
    {
        // The usual animation and the coin jingle both broadcast the pickup to the room.
        var emitter = CompOrNull<EmitSoundOnPickupComponent>(item);
        var original = emitter?.Sound;
        try
        {
            if (emitter != null)
                emitter.Sound = null;
            return _hands.TryPickupAnyHand(user, item, animate: false);
        }
        finally
        {
            if (emitter != null)
                emitter.Sound = original;
        }
    }
}
