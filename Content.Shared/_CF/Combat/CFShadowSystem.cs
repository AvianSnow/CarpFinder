using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFShadowComponent : Component
{
    public EntityUid? LastHit;
    public bool Spawn;
}

[RegisterComponent]
public sealed partial class CFStealShadowActionComponent : Component;

[RegisterComponent]
public sealed partial class CFStolenShadowComponent : Component
{
    public int Value;
    public TimeSpan RecoverAt;
    public EntityUid? Spawn;
}

public sealed partial class CFShadowSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFStealthSystem _stealth = default!;

    [SubscribeLocalEvent]
    private void OnSpent(Entity<CFShadowComponent> ent, ref CFActionsSpentEvent args)
    {
        ent.Comp.LastHit = null;
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFShadowComponent> ent, ref CFStrikeResolvedEvent args)
    {
        if (!_net.IsServer || ent.Comp.Spawn || args.User != ent.Owner || !args.Melee)
            return;

        ent.Comp.LastHit = args.Degree.IsSuccess() && HasComp<MobStateComponent>(args.Target)
            && CFVitalEnergies.IsLiving(EntityManager, args.Target)
            ? args.Target : null;
        if (!HasComp<ActorComponent>(ent))
            Steal(ent, true);
    }

    [SubscribeLocalEvent]
    private void OnSteal(Entity<CFStealShadowActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (_net.IsServer && !args.Handled && TryComp(args.Performer, out CFShadowComponent? shadow))
            args.Handled = Steal((args.Performer, shadow), false);
    }

    private bool Steal(Entity<CFShadowComponent> ent, bool npc)
    {
        if (ent.Comp.Spawn || ent.Comp.LastHit is not { } target || !Exists(target)
            || !_mobs.IsAlive(ent) || _mobs.IsDead(target) || !CFVitalEnergies.IsLiving(EntityManager, target)
            || _conditions.IsImmune(target, CFConditionKind.Enfeebled)
            || CompOrNull<CFStolenShadowComponent>(target)?.Value >= 4
            || npc && !_pool.TrySpendActions(ent, 1))
            return false;

        ent.Comp.LastHit = null;
        var stolen = EnsureComp<CFStolenShadowComponent>(target);
        if (stolen.Value++ == 0)
            stolen.RecoverAt = _timing.CurTime + EntityManager.System<CFAfflictionSystem>().WorldTime(60);
        if (_conditions.Value(target, CFConditionKind.Enfeebled) < stolen.Value)
            _conditions.SetMarker(target, CFConditionKind.Enfeebled, stolen.Value);

        if (stolen.Value == 3 && stolen.Spawn == null)
        {
            var spawn = SpawnAttachedTo("CFMobShadow", Transform(target).Coordinates);
            stolen.Spawn = spawn;
            SetSpawn(spawn, true);
            var ally = EnsureComp<CFCompanionComponent>(spawn);
            ally.Summoner = ent.Owner;
            Dirty(spawn, ally);
        }
        return true;
    }

    private void SetSpawn(EntityUid uid, bool spawn)
    {
        Comp<CFShadowComponent>(uid).Spawn = spawn;
        _conditions.SetMarker(uid, CFConditionKind.Clumsy, spawn ? 2 : 0);
        var actions = EntityManager.System<SharedActionsSystem>();
        foreach (var action in actions.GetActions(uid))
        {
            if (HasComp<CFStealShadowActionComponent>(action.Owner))
                actions.SetEnabled(action.Owner, !spawn);
        }
    }

    [SubscribeLocalEvent]
    private void OnDeath(Entity<CFStolenShadowComponent> ent, ref MobStateChangedEvent args)
    {
        if (!_net.IsServer || args.NewMobState != MobState.Dead)
            return;

        if (ent.Comp.Spawn is { } spawn && !TerminatingOrDeleted(spawn))
        {
            SetSpawn(spawn, false);
            RemCompDeferred<CFCompanionComponent>(spawn);
        }
        if (_conditions.Value(ent, CFConditionKind.Enfeebled) == ent.Comp.Value)
            _conditions.SetMarker(ent, CFConditionKind.Enfeebled, 0);
        ent.Comp.Spawn = null;
        RemCompDeferred<CFStolenShadowComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnGone(Entity<CFStolenShadowComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsServer && ent.Comp.Spawn is { } spawn && !TerminatingOrDeleted(spawn))
            QueueDel(spawn);
    }

    [SubscribeLocalEvent]
    private void OnTurn(Entity<CFShadowComponent> ent, ref CFTurnRefilledEvent args)
    {
        if (!_net.IsServer || HasComp<ActorComponent>(ent) || !_mobs.IsAlive(ent))
            return;

        if (Steal(ent, true))
            return;

        if (CompOrNull<CFMonsterAttacksComponent>(ent)?.Target != null
            && CompOrNull<CFStealthComponent>(ent)?.Active != true && _stealth.CanSlink(ent))
            _stealth.TryHide(ent);
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFStolenShadowComponent>();
        while (query.MoveNext(out var victim, out var stolen))
        {
            var value = _conditions.Value(victim, CFConditionKind.Enfeebled);
            if (value == 0)
                stolen.Value = 0;
            else if (_timing.CurTime >= stolen.RecoverAt)
            {
                if (value == stolen.Value)
                    _conditions.SetMarker(victim, CFConditionKind.Enfeebled, value - 1);
                stolen.Value--;
                stolen.RecoverAt += EntityManager.System<CFAfflictionSystem>().WorldTime(60);
            }

            if (stolen.Value == 0)
            {
                if (stolen.Spawn is { } spawn && !TerminatingOrDeleted(spawn))
                    QueueDel(spawn);
                RemCompDeferred<CFStolenShadowComponent>(victim);
            }
        }
    }
}
