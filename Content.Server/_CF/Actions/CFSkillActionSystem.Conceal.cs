using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Lighting;
using Content.Shared.Interaction;
using Content.Shared.Inventory.Events;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

/// <summary>An item hidden on its carrier. It is an ordinary item again as soon as it leaves the pocket.</summary>
[RegisterComponent]
public sealed partial class CFConcealedComponent : Component
{
    /// <summary>A thief whose Perception DC is no higher than this feels an empty pocket.</summary>
    [DataField]
    public int Stealth;
}

public sealed partial class CFSkillActionSystem
{
    /// <summary>The least a smuggler's die counts as when hiding something small: 10, or 15 as a master of Stealth.</summary>
    public int SmugglerDie(EntityUid user)
    {
        if (!Options(user).ExperiencedSmuggler)
            return 1;

        return Rank(user, "Stealth") >= CFProficiencyRank.Master ? 15 : 10;
    }

    private void AddConcealVerb(EntityUid user, EntityUid item, GetVerbsEvent<Verb> args)
    {
        if (!CanConceal(user, item))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-conceal-verb"),
            Act = () => TryConceal(user, item, out _),
        });
    }

    private bool CanConceal(EntityUid user, EntityUid item)
    {
        return HasComp<CFCombatantComponent>(user) && HasComp<CFAbilityScoreComponent>(user)
            && _mobState.IsAlive(user) && !_conditions.Incapacitated(user)
            && !_conditions.Has(user, CFConditionKind.Restrained) && _hands.IsHolding(user, item)
            && EntityManager.System<ActionBlockerSystem>().CanInteract(user, item)
            && PocketFor(user, user, item) != null;
    }

    /// <summary>
    /// Conceal an Object (Player Core): one action, Stealth against the Perception DC of everyone who can see. The item
    /// goes in a pocket either way, and those the check does not beat see it go.
    /// </summary>
    public bool TryConceal(EntityUid user, EntityUid item, out List<EntityUid> witnesses)
    {
        witnesses = new List<EntityUid>();
        if (!CanConceal(user, item) || PocketFor(user, user, item) is not { } slot
            || !_actions.TrySpendActions(user, 1, stealthy: true) || _conditions.DisruptsManipulation(user)
            || !_inventory.TryEquip(user, user, item, slot, silent: true))
            return false;

        var legend = Options(user).ExperiencedSmuggler && Rank(user, "Stealth") >= CFProficiencyRank.Legendary;
        var observers = Observers(user);
        // The total also decides whether a thief finds it later.
        var results = _conditions.RollGroupSkill(user, "Stealth", CFAbility.Dexterity,
            observers, 0, _conditions.PerceptionDc, out var total, SmugglerDie(user), secret: true);
        for (var i = 0; i < results.Count; i++)
        {
            if (legend || results[i].IsSuccess())
                continue;

            witnesses.Add(observers[i]);
            _popup.PopupEntity(Loc.GetString("cf-conceal-notice", ("user", user)), user, observers[i]);
        }

        EnsureComp<CFConcealedComponent>(item).Stealth = legend ? int.MaxValue : total;
        _popup.PopupEntity(Loc.GetString("cf-conceal-done"), user, user);
        return true;
    }

    /// <summary>Everyone awake who can see what the user does with its hands, nearest first.</summary>
    private List<EntityUid> Observers(EntityUid user)
    {
        var stealth = EntityManager.System<CFStealthSystem>();
        var light = EntityManager.System<CFLightSystem>();
        var interaction = EntityManager.System<SharedInteractionSystem>();
        var here = _transform.GetMapCoordinates(user);
        return EntityManager.System<EntityLookupSystem>()
            .GetEntitiesInRange<CFCombatantComponent>(here, CFStealthSystem.AwarenessTiles)
            .Select(mob => mob.Owner)
            .Where(other => other != user && _mobState.IsAlive(other)
                && !_conditions.Has(other, CFConditionKind.Blinded)
                && !_conditions.Petrified(other) && !stealth.IsUnseenBy(user, other)
                && light.Obscured(user, other) != CFObscured.Hidden
                && interaction.InRangeUnobstructed(other, user, CFStealthSystem.AwarenessTiles))
            .OrderBy(other => (_transform.GetWorldPosition(other) - here.Position).LengthSquared())
            .ToList();
    }

    [SubscribeLocalEvent]
    private void OnConcealedMoved(Entity<CFConcealedComponent> ent, ref GotUnequippedEvent args)
    {
        RemCompDeferred<CFConcealedComponent>(ent);
    }
}
