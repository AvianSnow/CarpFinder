using System.Numerics;
using Content.Server.CF.GOAP;
using Content.Shared.CCVar;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Time;
using Content.Shared.CF.Traits;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFHauntingComponent : Component
{
    public EntityCoordinates Home;
    public readonly Dictionary<EntityUid, TimeSpan> ImmuneUntil = new();
    public EntityUid? ReturnMarker;
    public TimeSpan NextMoan;
}

/// <summary>Stays at the original haunting even if the body is harvested.</summary>
[RegisterComponent]
public sealed partial class CFGhostReturnComponent : Component
{
    public EntityUid Remains;
    public TimeSpan Due;
}

public sealed partial class CFHauntingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    private static readonly HashSet<ProtoId<CFTraitPrototype>> MoanTraits =
        ["Auditory", "Divine", "Emotion", "Fear", "Mental"];

    private TimeSpan _nextThink;

    [SubscribeLocalEvent]
    private void OnInit(Entity<CFHauntingComponent> ghost, ref MapInitEvent args)
    {
        ghost.Comp.Home = Transform(ghost).Coordinates;
    }

    [SubscribeLocalEvent]
    private void OnState(Entity<CFHauntingComponent> ghost, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
        {
            if (ghost.Comp.ReturnMarker is { } pending)
                QueueDel(pending);
            ghost.Comp.ReturnMarker = null;
            return;
        }

        if (args.NewMobState != MobState.Dead || ghost.Comp.ReturnMarker != null
            || !ghost.Comp.Home.IsValid(EntityManager) || TerminatingOrDeleted(ghost.Owner))
            return;

        var days = _effects.Roll(2, 4, 0);
        var clocks = EntityQueryEnumerator<CFTimeComponent>();
        var interval = clocks.MoveNext(out var clock)
            && clock.TryGetRealSeconds(days * 86400f, CFTimeScale.CarpFinder, out var seconds)
            ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromDays(days);

        var marker = Spawn(null, ghost.Comp.Home);
        var pendingReturn = EnsureComp<CFGhostReturnComponent>(marker);
        pendingReturn.Remains = ghost.Owner;
        pendingReturn.Due = _timing.CurTime + interval;
        ghost.Comp.ReturnMarker = marker;
    }

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFHauntingComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterMoan"));
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFHauntingComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (args.Button == CFMonsterButton.Moan)
            args.Done = Moan(ent);
    }

    public bool CanHear(Entity<CFHauntingComponent> ghost, EntityUid target)
    {
        if (target == ghost.Owner || TerminatingOrDeleted(target) || !_mobs.IsAlive(target)
            || !CFVitalEnergies.IsLiving(EntityManager, target)
            || ghost.Comp.ImmuneUntil.GetValueOrDefault(target) > _timing.CurTime
            || _conditions.Deafened(target) || _conditions.IsImmune(target, CFConditionKind.Frightened)
            || _conditions.IsImmuneToTraits(target, MoanTraits))
            return false;

        var here = _transform.GetMapCoordinates(ghost);
        var there = _transform.GetMapCoordinates(target);
        return here.MapId == there.MapId && Vector2.DistanceSquared(here.Position, there.Position) <= 36f
            && _effects.CanReachCreature(ghost, here, target);
    }

    public bool Moan(Entity<CFHauntingComponent> ghost)
    {
        if (ghost.Comp.NextMoan > _timing.CurTime || !_mobs.IsAlive(ghost) || _conditions.Incapacitated(ghost)
            || _conditions.CannotActHostile(ghost) || !_pool.CanAffordActions(ghost, 1))
            return false;

        var listeners = new List<EntityUid>();
        foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(Transform(ghost).Coordinates, 6f))
        {
            if (CanHear(ghost, uid))
                listeners.Add(uid);
        }

        if (listeners.Count == 0 || !_pool.TrySpendActions(ghost, 1))
            return false;

        ghost.Comp.NextMoan = _timing.CurTime + TimeSpan.FromSeconds(0.6);
        foreach (var (uid, until) in ghost.Comp.ImmuneUntil)
        {
            if (until <= _timing.CurTime || TerminatingOrDeleted(uid))
                ghost.Comp.ImmuneUntil.Remove(uid);
        }
        _popup.PopupEntity(Loc.GetString("cf-ghost-commoner-moan"), ghost);
        foreach (var listener in listeners)
        {
            var save = _conditions.RollDefense(listener, CFDefenseType.Will, 21, out _, MoanTraits, ghost.Owner);
            if (save.IsSuccess())
                ghost.Comp.ImmuneUntil[listener] = _timing.CurTime + TimeSpan.FromMinutes(1);
            else
                _conditions.ApplyFrightened(listener, save == CFDegree.CriticalFailure ? 3 : 2);
        }
        return true;
    }

    public void CheckSite(Entity<CFHauntingComponent> ghost)
    {
        if (!ghost.Comp.Home.IsValid(EntityManager))
            return;

        var here = _transform.GetMapCoordinates(ghost);
        var home = _transform.ToMapCoordinates(ghost.Comp.Home);
        if (here.MapId != home.MapId || Vector2.DistanceSquared(here.Position, home.Position) > 24f * 24f)
            _transform.SetCoordinates(ghost.Owner, ghost.Comp.Home);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextThink)
            return;

        _nextThink = _timing.CurTime + TimeSpan.FromSeconds(0.2);
        var pending = EntityQueryEnumerator<CFGhostReturnComponent>();
        while (pending.MoveNext(out var marker, out var respawn))
        {
            if (_timing.CurTime < respawn.Due)
                continue;

            if (TerminatingOrDeleted(respawn.Remains) || _mobs.IsDead(respawn.Remains))
            {
                Spawn("CFMobGhostCommoner", Transform(marker).Coordinates);
                if (!TerminatingOrDeleted(respawn.Remains))
                    QueueDel(respawn.Remains);
            }

            QueueDel(marker);
        }

        var enabled = _config.GetCVar(CCVars.NPCEnabled);
        var query = EntityQueryEnumerator<CFHauntingComponent>();
        while (query.MoveNext(out var uid, out var spirit))
        {
            if (!_mobs.IsAlive(uid) || !spirit.Home.IsValid(EntityManager))
                continue;

            CheckSite((uid, spirit));

            if (!enabled || HasComp<ActorComponent>(uid) || !TryComp(uid, out CFGOAPComponent? brain)
                || !brain.Awake || brain.Paused || !CFGOAPSystem.Knows(brain, CFGOAPFact.TargetVisible)
                || brain.Target is not { } target || !CanHear((uid, spirit), target)
                || _conditions.Frightened(target) > 0)
                continue;

            Moan((uid, spirit));
        }
    }
}
