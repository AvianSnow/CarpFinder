using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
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

    private static readonly EntProtoId Command = "CFActCommandMount";

    [SubscribeLocalEvent]
    private void OnInit(Entity<CFTrainedMountComponent> ent, ref MapInitEvent args)
    {
        if (!_prototypes.TryIndex(ent.Comp.Animal, out var animal)
            || animal.Speeds.Find(s => s.Name == "Speed") is not { } land)
            return;

        var combat = EnsureComp<CFCombatantComponent>(ent);
        combat.SpeedFeet = land.Feet;
        combat.PrintedWill = CFPetMath.Present(animal, new CFCharacterBuildData(), null).Will;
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
        }

        if (TerminatingOrDeleted(ent))
            return;

        ent.Comp.Feet = 0f;
        ent.Comp.Until = TimeSpan.Zero;
        SetWaiting(ent, args.NewOperator != null);
        if (args.NewOperator is { } rider)
        {
            _actions.AddAction(rider, ref ent.Comp.Action, Command);
            _popup.PopupEntity(Loc.GetString("cf-mount-command-hint"), ent.Owner, rider);
        }
    }

    [SubscribeLocalEvent]
    private void OnCommand(Entity<CFCommandMountActionComponent> ent, ref CFActivityInstantEvent args)
    {
        var user = args.Performer;
        if (args.Handled || CompOrNull<BuckleComponent>(user)?.BuckledTo is not { } mount
            || !TryComp(mount, out CFTrainedMountComponent? animal) || animal.Action != ent.Owner
            || !animal.Waiting || !TryComp(mount, out CFCombatantComponent? combat))
            return;

        args.Handled = true;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Ride != true && !Obeys(user, (mount, animal)))
            return;

        animal.Feet = combat.SpeedFeet;
        animal.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        SetWaiting((mount, animal), false);
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFTrainedMountComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || _vehicles.HasOperator(ent.Owner)
            || !HasComp<CFCombatantComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-mount-command-stay"),
            Act = () =>
            {
                if (_vehicles.HasOperator(ent.Owner) || !_pool.TrySpendActions(user, 1) || !Obeys(user, ent))
                    return;

                ent.Comp.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
                SetWaiting(ent, true);
            },
        });
    }

    public int CommandBonus(EntityUid user, CFTrainedMountComponent animal)
    {
        return animal.Animal.Id is "CFPetWolf" or "CFPetGoblinDog"
            && CompOrNull<CFCombatOptionsComponent>(user)?.RoughRider == true ? 1 : 0;
    }

    private bool Obeys(EntityUid user, Entity<CFTrainedMountComponent> animal)
    {
        var degree = _conditions.RollSkill(user, animal.Owner, "Nature", CFAbility.Wisdom, CFDefenseType.Will,
            itemBonus: CommandBonus(user, animal.Comp));
        if (degree >= CFDegree.Success)
            return true;

        _popup.PopupEntity(Loc.GetString("cf-mount-command-refused"), animal.Owner, user);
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
