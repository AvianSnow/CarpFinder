using System.Linq;
using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Combat;

[Serializable, NetSerializable]
public enum CFWerewolfShape : byte
{
    Hybrid,
    Human,
    Wolf,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFWerewolfComponent : Component
{
    [DataField, AutoNetworkedField] public CFWerewolfShape Shape;
    // A curse adds this component at runtime on both peers, without the werewolf prototype.
    [DataField] public SpriteSpecifier.Rsi Hybrid = new(new ResPath("_CF/Mobs/Creatures/Humanoid/werewolf.rsi"), "live");
    [DataField] public SpriteSpecifier.Rsi Wolf = new(new ResPath("_CF/Mobs/Creatures/Animal/wolf.rsi"), "wolf");
}

[RegisterComponent, NetworkedComponent]
public sealed partial class CFMoonFrenzyComponent : Component;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFMoonRampageComponent : Component
{
    [DataField, AutoNetworkedField] public bool Sleeping;
}

[RegisterComponent]
public sealed partial class CFSilveredWeaponComponent : Component;

[RegisterComponent]
public sealed partial class CFCrabShellComponent : Component
{
    // A later knockdown is a new component and does not inherit the previous Trip's critical effect.
    public KnockedDownComponent? FlippedWhile;
}

public sealed partial class CFWerewolfBiteEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target || entities.HasComponent<CFWerewolfComponent>(target))
            return;

        if (entities.HasComponent<HumanoidProfileComponent>(target)
            || entities.TryGetComponent(target, out CFTraitComponent? traits) && traits.HasTrait("Humanoid"))
            entities.System<CFAfflictionSystem>().Expose(target, "WerewolfCurse");
    }
}

public sealed partial class CFWoodlandMonsterSystem : EntitySystem
{
    private const string WolfSpeed = "cf-werewolf-speed";

    [Dependency] private INetManager _net = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFWerewolfComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterShapeHybrid"));
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterShapeHuman"));
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterShapeWolf"));
    }

    private static CFWerewolfShape? ShapeOf(CFMonsterButton button) => button switch
    {
        CFMonsterButton.ShapeHybrid => CFWerewolfShape.Hybrid,
        CFMonsterButton.ShapeHuman => CFWerewolfShape.Human,
        CFMonsterButton.ShapeWolf => CFWerewolfShape.Wolf,
        _ => null,
    };

    [SubscribeLocalEvent]
    private void OnButtonState(Entity<CFWerewolfComponent> ent, ref CFMonsterButtonStateEvent args)
    {
        if (ShapeOf(args.Button) is not { } shape)
            return;

        args.Toggled = ent.Comp.Shape == shape;
        args.Enabled = !args.Toggled && !HasComp<CFMoonFrenzyComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFWerewolfComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (ShapeOf(args.Button) is { } shape)
            args.Done = ChangeShape(ent, shape);
    }

    public bool ChangeShape(EntityUid user, CFWerewolfShape shape)
    {
        if (!_net.IsServer || !TryComp(user, out CFWerewolfComponent? wolf) || wolf.Shape == shape || HasComp<CFMoonFrenzyComponent>(user)
            || !_mobs.IsAlive(user) || _conditions.Incapacitated(user)
            || !HasComp<CFMonsterAttacksComponent>(user)
            || shape == CFWerewolfShape.Wolf && _hands.EnumerateHeld(user).Any()
            || !_actions.TrySpendActions(user, 1))
            return false;

        SetShape(user, wolf, shape);
        return true;
    }

    /// <summary>Moonrise and dawn force a change without spending actions or requiring empty hands.</summary>
    public void SetShape(EntityUid user, CFWerewolfComponent wolf, CFWerewolfShape shape)
    {
        if (!_net.IsServer)
            return;

        wolf.Shape = shape;
        Dirty(user, wolf);
        _bonuses.RemoveBonusesFrom(user, WolfSpeed);
        if (shape == CFWerewolfShape.Wolf)
            _bonuses.AddPermanentBonus(user, CFBonusStat.Speed, CFBonusType.Untyped, 15, source: WolfSpeed);

        if (TryComp(user, out CFMonsterAttacksComponent? attacks) && !HasComp<CFMoonRampageComponent>(user))
        {
            var system = EntityManager.System<CFMonsterAttackSystem>();
            system.Select((user, attacks), system.Best((user, attacks)));
        }
    }

    [SubscribeLocalEvent]
    private void OnRampageStart(Entity<CFMoonRampageComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnRampageEnd(Entity<CFMoonRampageComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnRampageMove(Entity<CFMoonRampageComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnRampageInteract(Entity<CFMoonRampageComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnRampageAttack(Entity<CFMoonRampageComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnRampageConscious(Entity<CFMoonRampageComponent> ent, ref ConsciousAttemptEvent args)
    {
        if (ent.Comp.Sleeping)
            args.Cancelled = true;
    }

    public int SilverWeakness(EntityUid target, EntityUid weapon)
    {
        return HasComp<CFWerewolfComponent>(target) && HasComp<CFSilveredWeaponComponent>(weapon) ? 5 : 0;
    }

    public void Flip(EntityUid crab)
    {
        if (TryComp(crab, out CFCrabShellComponent? shell) && TryComp(crab, out KnockedDownComponent? prone))
            shell.FlippedWhile = prone;
    }

    public bool Flipped(EntityUid crab)
    {
        return TryComp(crab, out CFCrabShellComponent? shell)
               && shell.FlippedWhile != null && shell.FlippedWhile == CompOrNull<KnockedDownComponent>(crab);
    }

    public bool TryScuttle(EntityUid crab, EntityUid attacker)
    {
        if (!_net.IsServer || !HasComp<CFCrabShellComponent>(crab) || !_mobs.IsAlive(crab)
            || !_blocker.CanMove(crab) || _conditions.IsProne(crab) || _conditions.Incapacitated(crab)
            || _conditions.Has(crab, CFConditionKind.Immobilized) || _conditions.Has(crab, CFConditionKind.Restrained)
            || _conditions.Has(crab, CFConditionKind.Blinded) || _stealth.IsUnseenBy(attacker, crab)
            || !TryComp(crab, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted)
            || !_interaction.InRangeUnobstructed(crab, attacker, 0f))
            return false;

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(crab, options);
        _popup.PopupEntity(Loc.GetString("cf-crab-scuttle"), crab);
        return true;
    }

    /// <summary>A short sidestep after the attack, if either side is clear.</summary>
    public void FinishScuttle(EntityUid crab, EntityUid attacker)
    {
        if (!_mobs.IsAlive(crab) || !_blocker.CanMove(crab) || _conditions.IsProne(crab)
            || _conditions.Has(crab, CFConditionKind.Immobilized) || _conditions.Has(crab, CFConditionKind.Restrained)
            || TerminatingOrDeleted(attacker) || Transform(crab).GridUid is not { } grid
            || !TryComp(grid, out MapGridComponent? map))
            return;

        var here = _transform.GetMapCoordinates(crab);
        var delta = here.Position - _transform.GetWorldPosition(attacker);
        if (delta.LengthSquared() < 0.01f)
            return;

        var side = Vector2.Normalize(new Vector2(-delta.Y, delta.X));
        for (var i = 0; i < 2; i++, side = -side)
        {
            var end = new MapCoordinates(here.Position + side, here.MapId);
            var tile = _maps.WorldToTile(grid, map, end.Position);
            if (!_maps.TryGetTileRef(grid, map, tile, out var floor) || floor.Tile.IsEmpty
                || !_interaction.InRangeUnobstructed(crab, end, 1.1f))
                continue;

            _physics.SetLinearVelocity(crab, side * 6f);
            return;
        }
    }
}
