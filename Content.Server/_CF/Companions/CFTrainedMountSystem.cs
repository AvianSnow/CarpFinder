using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Companions;

public sealed partial class CFTrainedMountSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private VehicleSystem _vehicles = default!;

    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private static readonly EntProtoId Command = "CFActCommandMount";
    private static readonly EntProtoId Leap = "CFActCommandLeap";
    private static readonly EntProtoId Strike = "CFActCommandStrike";

    [SubscribeLocalEvent]
    private void OnInit(Entity<CFTrainedMountComponent> ent, ref MapInitEvent args)
    {
        if (!_prototypes.TryIndex(ent.Comp.Animal, out var animal)
            || animal.Speeds.Find(s => s.Name == "Speed") is not { } land)
            return;

        var combat = EnsureComp<CFCombatantComponent>(ent);
        combat.SpeedFeet = land.Feet;
        var block = CFPetMath.Present(animal, new CFCharacterBuildData(), null);
        combat.PrintedWill = block.Will;
        combat.PrintedPerception = block.Perception;
        EntityManager.System<CFCharacterFeatureSystem>().GrantPetSenses(ent, animal.Senses);
        Dirty(ent, combat);
        var scale = land.Feet / 25f;
        _movement.ChangeBaseSpeed(ent.Owner, 2.5f * scale, 4.5f * scale, 20f);
    }

    [SubscribeLocalEvent]
    private void OnDriver(Entity<CFTrainedMountComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if (args.OldOperator != null)
        {
            _actions.RemoveAction(ent.Comp.Action);
            ent.Comp.Action = null;
            _actions.RemoveAction(ent.Comp.Leap);
            ent.Comp.Leap = null;
            _actions.RemoveAction(ent.Comp.Strike);
            ent.Comp.Strike = null;
        }

        if (TerminatingOrDeleted(ent))
            return;

        ent.Comp.Feet = 0f;
        ent.Comp.Until = TimeSpan.Zero;
        SetWaiting(ent, args.NewOperator != null);
        if (args.NewOperator is { } rider)
        {
            _actions.AddAction(rider, ref ent.Comp.Action, Command);
            _actions.AddAction(rider, ref ent.Comp.Leap, Leap);
            _actions.AddAction(rider, ref ent.Comp.Strike, Strike);
            _popup.PopupEntity(Loc.GetString("cf-mount-command-hint"), ent.Owner, rider);
        }
    }

    [SubscribeLocalEvent]
    private void OnCommand(Entity<CFCommandMountActionComponent> ent, ref CFActivityInstantEvent args)
    {
        var user = args.Performer;
        if (args.Handled || CompOrNull<BuckleComponent>(user)?.BuckledTo is not { } mount
            || !TryComp(mount, out CFTrainedMountComponent? animal) || animal.Action != ent.Owner
            || !animal.Waiting || HasComp<CFLeapingComponent>(mount) || !TryComp(mount, out CFCombatantComponent? combat)
            || !CanHearOrder(user, mount) || _conditions.IsProne(mount))
            return;

        args.Handled = true;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Ride != true && !Obeys(user, (mount, animal), CFAnimalOrder.Stride))
            return;

        animal.Feet = combat.SpeedFeet;
        animal.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        SetWaiting((mount, animal), false);
    }

    [SubscribeLocalEvent]
    private void OnLeap(Entity<CFCommandLeapActionComponent> ent, ref CFActivityInstantEvent args)
    {
        var user = args.Performer;
        var moves = EntityManager.System<CFManeuverSystem>();
        if (args.Handled || CompOrNull<BuckleComponent>(user)?.BuckledTo is not { } animal
            || !TryComp(animal, out CFTrainedMountComponent? mount) || mount.Leap != ent.Owner
            || !CanHearOrder(user, animal) || HasComp<CFLeapingComponent>(animal)
            || CompOrNull<CFConditionComponent>(animal) is { Grabbed: true } or { Immobilized: true }
            || _conditions.Has(animal, CFConditionKind.Restrained) || !moves.CanUse(animal, CFBasicAction.Leap))
            return;

        args.Handled = true;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Ride != true && !Obeys(user, (animal, mount), CFAnimalOrder.Leap))
            return;

        if (moves.TryUse(animal, CFBasicAction.Leap))
        {
            mount.Until = TimeSpan.Zero;
            SetWaiting((animal, mount), true);
        }
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFCommandStrikeActionComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || CompOrNull<BuckleComponent>(user)?.BuckledTo is not { } animal
            || !TryComp(animal, out CFTrainedMountComponent? mount) || mount.Strike != ent.Owner
            || user == target || animal == target || !CanHearOrder(user, animal) || !_mobs.IsAlive(target)
            || !HasComp<CFCombatantComponent>(target) || HasComp<CFLeapingComponent>(animal)
            || _conditions.CannotActHostile(user) || _conditions.CannotActHostile(animal)
            || _conditions.IsCharmedAgainst(user, target) || _conditions.IsCharmedAgainst(animal, target))
            return;

        var factions = EntityManager.System<CFFactionSystem>();
        var stealth = EntityManager.System<CFStealthSystem>();
        var sizes = EntityManager.System<CFSizeSystem>();
        if (!factions.CanHarm(user, target) || !factions.CanHarm(animal, target)
            || stealth.Detection(target, user) == CFDetection.Undetected
            || stealth.Detection(target, animal) == CFDetection.Undetected
            || !sizes.InReach(animal, target, 5)
            || !_interaction.InRangeUnobstructed(animal, target, sizes.ReachTo(animal, target, 5))
            || !_pool.CanAffordActions(animal, 1))
            return;

        // Ride only makes movement automatic. The animal makes the attack and takes its own penalty.
        args.Handled = true;
        if (!Obeys(user, (animal, mount), CFAnimalOrder.Strike) || !_pool.TrySpendActions(animal, 1))
            return;

        var strikes = EntityManager.System<CFStrikeSystem>();
        strikes.PerformStrike(animal, target, strikes.UnarmedStats(animal), animal, melee: true);
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFTrainedMountComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanOrder(user, ent))
            return;

        AddLessons(ent, user, args);
        if (_conditions.IsProne(ent))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-mount-command-stand"),
                Act = () => Order(user, ent, CFAnimalOrder.Stand),
            });
            return;
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-mount-command-stay"),
            Act = () => Order(user, ent, CFAnimalOrder.Stay),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-mount-command-down"),
            Act = () => Order(user, ent, CFAnimalOrder.LieDown),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-mount-command-seek"),
            Act = () => Order(user, ent, CFAnimalOrder.Seek),
        });
    }

    private bool CanHearOrder(EntityUid user, EntityUid animal)
    {
        return _mobs.IsAlive(user) && _mobs.IsAlive(animal) && !_conditions.Incapacitated(user)
            && !_conditions.Incapacitated(animal) && !_conditions.Deafened(animal)
            && _blocker.CanSpeak(user) && !HasComp<ActorComponent>(animal);
    }

    private bool CanOrder(EntityUid user, EntityUid animal)
    {
        return user != animal && HasComp<CFCombatantComponent>(user) && !_vehicles.HasOperator(animal)
            && CanHearOrder(user, animal) && _blocker.CanInteract(user, animal)
            && _interaction.InRangeUnobstructed(user, animal);
    }

    public bool Order(EntityUid user, EntityUid animal, CFAnimalOrder order)
    {
        if (!TryComp(animal, out CFTrainedMountComponent? mount) || !CanOrder(user, animal)
            || order is not (CFAnimalOrder.Stay or CFAnimalOrder.Stand or CFAnimalOrder.LieDown or CFAnimalOrder.Seek)
            || _conditions.IsProne(animal) != (order == CFAnimalOrder.Stand)
            || !_pool.TrySpendCommand(user) || !Obeys(user, (animal, mount), order))
            return false;

        if (order == CFAnimalOrder.Seek)
        {
            var spot = EntityManager.System<SharedTransformSystem>().GetMapCoordinates(animal);
            return EntityManager.System<CFStealthSystem>().TrySeek(animal, spot, user);
        }

        if (order == CFAnimalOrder.Stand)
        {
            if (!_stun.TryStanding(animal))
                return false;
            _stun.SetAutoStand(animal, true);
            return true;
        }

        if (order == CFAnimalOrder.LieDown)
        {
            if (!_stun.TryKnockdown(animal, null, autoStand: false, drop: false, force: true))
                return false;
            mount.Until = TimeSpan.Zero;
            mount.Resting = true;
        }
        else
            mount.Until = _timing.CurTime + TimeSpan.FromSeconds(6);

        SetWaiting((animal, mount), true);
        return true;
    }

    public int CommandBonus(EntityUid user, CFTrainedMountComponent animal)
    {
        return animal.Animal.Id is "CFPetWolf" or "CFPetGoblinDog"
            && CompOrNull<CFCombatOptionsComponent>(user)?.RoughRider == true ? 1 : 0;
    }

    private bool Obeys(EntityUid user, Entity<CFTrainedMountComponent> animal, CFAnimalOrder order)
    {
        return Knows(animal.Comp, user, order)
            || ObeysOrder(user, animal, CFNpcAttitude.Indifferent, CommandBonus(user, animal.Comp));
    }

    public bool ObeysOrder(EntityUid user, EntityUid animal, CFNpcAttitude attitude, int bonus = 0)
    {
        if (attitude <= CFNpcAttitude.Unfriendly)
            return false;

        var perform = CompOrNull<CFCombatOptionsComponent>(user)?.ZoophonicCommunication == true
            && _conditions.PerformanceBeatsNature(user);
        var degree = perform
            ? _conditions.RollSkill(user, animal, "Performance", CFAbility.Charisma, CFDefenseType.Will, itemBonus: bonus)
            : _conditions.RollSkill(user, animal, "Nature", CFAbility.Wisdom, CFDefenseType.Will, itemBonus: bonus);
        if (attitude == CFNpcAttitude.Helpful)
            degree = CFDegrees.Improve(degree);
        if (degree >= CFDegree.Success)
            return true;

        _popup.PopupEntity(Loc.GetString("cf-mount-command-refused"), animal, user);
        return false;
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFTrainedMountComponent> ent, ref MoveEvent args)
    {
        if (args.OnlyRotation || ent.Comp.Waiting || ent.Comp.Feet <= 0f)
            return;

        ent.Comp.Feet -= (args.NewPosition.Position - args.OldPosition.Position).Length() * CFMelee.FeetPerTile;
        if (args.ParentChanged || ent.Comp.Feet <= 0f)
            SetWaiting(ent, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CFTrainedMountComponent>();
        while (query.MoveNext(out var uid, out var animal))
        {
            if (animal.Resting && !_conditions.IsProne(uid))
            {
                animal.Resting = false;
                SetWaiting((uid, animal), _vehicles.HasOperator(uid));
            }

            if (animal.Until == TimeSpan.Zero || _timing.CurTime < animal.Until)
                continue;

            animal.Until = TimeSpan.Zero;
            SetWaiting((uid, animal), _vehicles.HasOperator(uid));
        }
    }

    private void SetWaiting(Entity<CFTrainedMountComponent> ent, bool waiting)
    {
        ent.Comp.Waiting = waiting;
        if (waiting)
            ent.Comp.Feet = 0;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }
}
