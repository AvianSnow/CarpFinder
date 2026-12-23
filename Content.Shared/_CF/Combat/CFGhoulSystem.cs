using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFConsumeFleshActionComponent : Component;

[RegisterComponent]
public sealed partial class CFSwiftLeapActionComponent : Component;

[RegisterComponent]
public sealed partial class CFFreshCorpseComponent : Component
{
    public TimeSpan Until;
    public readonly HashSet<EntityUid> Fed = new();
}

public sealed partial class CFGhoulSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    [SubscribeLocalEvent]
    private void OnDeath(MobStateChangedEvent args)
    {
        if (!_net.IsServer)
            return;

        if (args.NewMobState != MobState.Dead)
        {
            RemComp<CFFreshCorpseComponent>(args.Target);
            return;
        }

        EnsureComp<CFFreshCorpseComponent>(args.Target).Until =
            _timing.CurTime + EntityManager.System<CFAfflictionSystem>().WorldTime(60);
    }

    [SubscribeLocalEvent]
    private void OnEat(Entity<CFConsumeFleshActionComponent> ent, ref CFActivityTargetEvent args)
    {
        if (_net.IsServer && !args.Handled)
            args.Handled = Consume(args.Performer, args.Target, false);
    }

    private bool Consume(EntityUid user, EntityUid target, bool npc)
    {
        if (!HasComp<CFGhoulWhispersComponent>(user) || !_mobs.IsAlive(user)
            || !TryComp(user, out CFCombatantComponent? combat) || combat.CurrentHp >= combat.MaxHp
            || !TryComp(target, out CFFreshCorpseComponent? corpse) || !_mobs.IsDead(target)
            || corpse.Until <= _timing.CurTime || corpse.Fed.Contains(user)
            || !_interaction.InRangeUnobstructed(user, target, 1.5f)
            || EntityManager.System<CFConditionSystem>().ImmuneToHealing(user)
            || npc && !_pool.TrySpendActions(user, 1))
            return false;

        corpse.Fed.Add(user);
        var amount = _random.Next(1, 7);
        for (var i = 0; i < combat.Level / 2; i++)
            amount += _random.Next(1, 7);
        EntityManager.System<CFDyingSystem>().RestoreHitPoints(user, amount, user, voidHealing: true);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnLeap(Entity<CFSwiftLeapActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (_net.IsServer && !args.Handled)
            args.Handled = SwiftLeap(args.Performer, null);
    }

    private bool SwiftLeap(EntityUid user, EntityUid? enemy)
    {
        if (!HasComp<CFGhoulWhispersComponent>(user) || !_mobs.IsAlive(user)
            || !TryComp(user, out CFCombatantComponent? combat) || combat.SpeedFeet <= 0
            || !EntityManager.System<ActionBlockerSystem>().CanMove(user) || HasComp<CFLeapingComponent>(user)
            || CompOrNull<CFConditionComponent>(user)?.Immobilized == true
            || EntityManager.System<CFConditionSystem>().IsProne(user))
            return false;

        var xform = Transform(user);
        var tiles = combat.SpeedFeet / (2f * CFMelee.FeetPerTile);
        var offset = xform.LocalRotation.ToWorldVec() * tiles;
        if (enemy is { } target)
        {
            if (!Exists(target) || !_mobs.IsAlive(target) || Transform(target).ParentUid != xform.ParentUid
                || !EntityManager.System<CFFactionSystem>().CanHarm(user, target)
                || !_interaction.InRangeUnobstructed(user, target, tiles + 1f)
                || !_pool.CanAffordActions(user, 1))
                return false;

            var delta = Transform(target).LocalPosition - xform.LocalPosition;
            var gap = delta.Length();
            if (gap <= 1.5f)
                return false;
            offset = delta * (Math.Min(tiles, gap - 1f) / gap);
        }

        EnsureComp<CFLeapingComponent>(user);
        if (!EntityManager.System<ThrowingSystem>().TryThrow(user, xform.Coordinates.Offset(offset), 10f, doSpin: false))
        {
            RemComp<CFLeapingComponent>(user);
            return false;
        }
        if (enemy != null)
            _pool.TrySpendActions(user, 1);
        EntityManager.System<CFReactionSystem>().CoverSteps(user, tiles / 10f + 0.1f);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnTurn(Entity<CFGhoulWhispersComponent> ent, ref CFTurnRefilledEvent args)
    {
        if (!_net.IsServer || HasComp<ActorComponent>(ent) || !_mobs.IsAlive(ent))
            return;

        foreach (var corpse in _lookup.GetEntitiesInRange<CFFreshCorpseComponent>(_transform.GetMapCoordinates(ent), 1.5f))
        {
            if (Consume(ent, corpse.Owner, true))
                return;
        }

        if (CompOrNull<CFMonsterAttacksComponent>(ent)?.Target is { } target)
            SwiftLeap(ent, target);
    }
}
