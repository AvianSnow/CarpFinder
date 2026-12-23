using System.Linq;
using System.Numerics;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFWillingMuskTargetComponent : Component
{
    public EntityUid Creeper;
    public TimeSpan Until;
}

/// <summary>Compelled movement and the creeper's three-action attack. A player and the AI use the same action.</summary>
public sealed partial class CFYellowMuskSystem : EntitySystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly HashSet<ProtoId<CFTraitPrototype>> Mental = new() { "Mental" };

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<CFPollenDrawComponent, CFPollenExposureComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out _, out var pollen, out var combat))
        {
            if (_timing.CurTime < pollen.NextStep || pollen.ImmuneUntil > _timing.CurTime
                || !_conditions.Has(uid, CFConditionKind.Fascinated) || !_mobs.IsAlive(uid)
                || TerminatingOrDeleted(pollen.Creeper) || !_mobs.IsAlive(pollen.Creeper))
                continue;

            pollen.NextStep = _timing.CurTime + TimeSpan.FromSeconds(0.25);
            if (_conditions.Has(uid, CFConditionKind.Immobilized) || _conditions.Incapacitated(uid)
                || Unconscious(uid) || Transform(uid).Anchored)
                continue;

            var distance = Vector2.Distance(_transform.GetWorldPosition(uid), _transform.GetWorldPosition(pollen.Creeper));
            if (distance <= 1.5f && _interaction.InRangeUnobstructed(uid, pollen.Creeper, 1.5f))
                continue;

            if (pollen.StrideFeet < 5 && !_pool.CanAffordActions(uid, 1)
                || !_steering.TryLureStep(uid, pollen.Creeper, out var next))
                continue;

            if (pollen.StrideFeet < 5)
            {
                if (combat.SpeedFeet < 5 || !_pool.TrySpendActions(uid, 1))
                    continue;

                pollen.StrideFeet = combat.SpeedFeet;
            }

            pollen.StrideFeet -= 5;
            _transform.SetMapCoordinates(uid, next);
        }
    }

    private bool Unconscious(EntityUid uid)
    {
        return _mobs.IsCritical(uid) || HasComp<SleepingComponent>(uid)
               || CompOrNull<CFCombatantComponent>(uid)?.CurrentHp <= 0
               || CompOrNull<CFConditionComponent>(uid)?.KnockedOutUntil > _timing.CurTime;
    }

    private bool WithinTendrils(EntityUid creeper, EntityUid target)
    {
        return creeper != target && HasComp<CFYellowMuskCreeperComponent>(creeper) && _mobs.IsAlive(creeper)
               && !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target)
               && !_mobs.IsDead(target) && TryComp(target, out CFCombatantComponent? combat)
               && combat.Size is CFSize.Small or CFSize.Medium or CFSize.Large
               && (HasComp<HumanoidProfileComponent>(target) || CompOrNull<CFTraitComponent>(target)?.HasTrait("Humanoid") == true)
               && !_conditions.IsImmuneToTraits(target, Mental) && _sizes.InReach(creeper, target, 10)
               && _interaction.InRangeUnobstructed(creeper, target, _sizes.ReachTo(creeper, target, 10));
    }

    [SubscribeLocalEvent]
    private void OnVolunteer(Entity<CFYellowMuskCreeperComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanInteract || !WithinTendrils(ent, user))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-pollen-willing"),
            Act = () =>
            {
                if (!WithinTendrils(ent, user))
                    return;

                var willing = EnsureComp<CFWillingMuskTargetComponent>(user);
                willing.Creeper = ent.Owner;
                willing.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
            },
        });
    }

    public bool CanBore(EntityUid creeper, EntityUid target)
    {
        return WithinTendrils(creeper, target) && !_conditions.CannotActHostile(creeper)
               && (Unconscious(target)
                   || HasComp<CFPollenDrawComponent>(target) && _conditions.Has(target, CFConditionKind.Fascinated)
                   || TryComp(target, out CFWillingMuskTargetComponent? willing)
                   && willing.Creeper == creeper && willing.Until > _timing.CurTime);
    }

    public bool TryBore(EntityUid creeper, EntityUid target)
    {
        if (!CanBore(creeper, target) || !_pool.CanAffordActions(creeper, 3))
            return false;

        foreach (var action in _actions.GetActions(creeper))
        {
            if (!HasComp<CFBoreIntoBrainComponent>(action) || _actions.IsCooldownActive(action.Comp))
                continue;

            var ev = new CFActivityTargetEvent { Target = target };
            _actions.PerformAction(creeper, action, ev);
            return ev.Handled;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnBore(Entity<CFBoreIntoBrainComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || !CanBore(user, target) || !_pool.CanAffordActions(user, 3))
            return;

        args.Handled = true;
        var save = _conditions.RollDefense(target, CFDefenseType.Fortitude, 18, out _, Mental, user);
        if (save.IsSuccess())
            return;

        var severity = _conditions.Stupefied(target) + (save == CFDegree.CriticalFailure ? 2 : 1);
        if (!_conditions.ApplyCondition(target, CFConditionKind.Stupefied, severity, 86400, user, 18)
            || _conditions.Stupefied(target) < 5)
            return;

        // A body queued for deletion takes its contents with it. Never convert while an item remains.
        if (!DropGear(target))
            return;

        var thrall = SpawnAttachedTo("CFMobYellowMuskThrall", Transform(target).Coordinates);
        Comp<CFYellowMuskThrallComponent>(thrall).ParentCreeper = user;
        if (_minds.TryGetMind(target, out var mind, out _))
            _minds.TransferTo(mind, thrall);
        _popup.PopupEntity(Loc.GetString("cf-pollen-thrall"), thrall);
        QueueDel(target);
    }

    private bool DropGear(EntityUid target)
    {
        foreach (var item in _hands.EnumerateHeld(target).ToArray())
        {
            if (!_hands.TryDrop(target, item, checkActionBlocker: false) && _hands.IsHolding(target, item))
                return false;
        }

        var slots = _inventory.GetSlotEnumerator(target);
        while (slots.MoveNext(out var container, out var slot))
        {
            if (container.ContainedEntity != null && !_inventory.TryUnequip(target, slot.Name, silent: true, force: true))
                return false;
        }

        var remaining = _inventory.GetSlotEnumerator(target);
        return !remaining.NextItem(out _) && !_hands.EnumerateHeld(target).Any();
    }
}
