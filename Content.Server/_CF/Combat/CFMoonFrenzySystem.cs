using System.Numerics;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Steering;
using Content.Server.CF.Outdoors;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Time;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFMoonBodyComponent : Component
{
    public long Night;
    public CFSize OriginalSize;
    public int OriginalReach;
    public float Height;
    public float Width;
    public int StrideFeet;
    public bool Cursed;
    public bool PausedBrain;
}

[RegisterComponent]
public sealed partial class CFMoonSaveComponent : Component
{
    public long LastNight = -1;
}

/// <summary>Natural werewolves frenzy automatically. An afflicted humanoid instead rolls once at moonrise.</summary>
public sealed partial class CFMoonFrenzySystem : EntitySystem
{
    [Dependency] private CFGOAPDriverSystem _driver = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private CFOutdoorsSystem _outdoors = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFAfflictionSystem _afflictions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFWoodlandMonsterSystem _wolves = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const string Curse = "WerewolfCurse";
    private TimeSpan _next;
    private readonly List<Entity<CFMoonBodyComponent>> _ending = new();

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        if (_outdoors.Clock() is { } clock)
            ApplyClock(clock, _ticker.RoundId, _timing.CurTime - _ticker.RoundStartTimeSpan);
    }

    public void ApplyClock(CFTimeComponent clock, int roundId, TimeSpan sinceDawn)
    {
        var moon = clock.FullMoon(roundId, sinceDawn);
        _ending.Clear();
        var bodies = EntityQueryEnumerator<CFMoonBodyComponent>();
        while (bodies.MoveNext(out var uid, out var body))
        {
            var cured = body.Cursed && _afflictions.Stage(uid, Curse) == null;
            if (moon?.Day != body.Night || cured || _mobs.IsDead(uid))
                _ending.Add((uid, body));
        }

        foreach (var ending in _ending)
        {
            var fatigue = !_mobs.IsDead(ending) && (!ending.Comp.Cursed || _afflictions.Stage(ending, Curse) != null);
            Restore(ending, ending.Comp, clock, fatigue);
        }
        _ending.Clear();

        if (moon is not { } night)
            return;

        var natural = EntityQueryEnumerator<CFWerewolfComponent, CFCombatantComponent>();
        while (natural.MoveNext(out var uid, out _, out var combat))
        {
            if (!HasComp<CFMoonBodyComponent>(uid) && _mobs.IsAlive(uid))
                TransformWolf(uid, combat, night.Day, cursed: false);
        }

        var bitten = EntityQueryEnumerator<CFAfflictionsComponent, CFCombatantComponent>();
        while (bitten.MoveNext(out var uid, out var afflictions, out var combat))
        {
            if (HasComp<CFWerewolfComponent>(uid) || !_mobs.IsAlive(uid))
                continue;

            foreach (var active in afflictions.Active)
            {
                if (active.Id.Id != Curse || active.AcquiredAt > _timing.CurTime - night.Elapsed)
                    continue;

                var save = EnsureComp<CFMoonSaveComponent>(uid);
                if (save.LastNight == night.Day)
                    break;

                save.LastNight = night.Day;
                var curse = _prototypes.Index<CFAfflictionPrototype>(Curse);
                if (!_conditions.RollDefense(uid, curse.Defense, curse.Dc, out _, curse.Traits).IsSuccess())
                    TransformWolf(uid, combat, night.Day, cursed: true);
                break;
            }
        }

        var rampages = EntityQueryEnumerator<CFMoonRampageComponent, CFMoonBodyComponent>();
        while (rampages.MoveNext(out var uid, out var controlled, out var body))
        {
            if (!_mobs.IsAlive(uid))
                continue;

            if (night.AfterMidnight)
            {
                if (!controlled.Sleeping)
                {
                    controlled.Sleeping = true;
                    Dirty(uid, controlled);
                    _popup.PopupEntity(Loc.GetString("cf-moon-sleep"), uid, uid);
                }

                // Keep the knockdown short so curing the curse mid-night cannot leave a long stun.
                _stun.TryKnockdown(uid, TimeSpan.FromSeconds(0.6), refresh: true, drop: false, force: true);
            }
            else
                Rampage(uid, body);
        }
    }

    private void TransformWolf(EntityUid uid, CFCombatantComponent combat, long day, bool cursed)
    {
        EntityManager.System<CFBattleFormSystem>().End(uid);
        var body = EnsureComp<CFMoonBodyComponent>(uid);
        var appearance = EnsureComp<CFBodySizeComponent>(uid);
        body.Night = day;
        body.Cursed = cursed;
        body.OriginalSize = combat.Size;
        body.OriginalReach = combat.NaturalReachFeet;
        body.Height = appearance.Height;
        body.Width = appearance.Width;
        EnsureComp<CFMoonFrenzyComponent>(uid);
        if (cursed)
        {
            EnsureComp<CFMoonRampageComponent>(uid);
            if (TryComp(uid, out CFGOAPComponent? brain) && !brain.Paused)
            {
                _driver.Pause(uid);
                body.PausedBrain = true;
            }
        }
        _wolves.SetShape(uid, EnsureComp<CFWerewolfComponent>(uid), CFWerewolfShape.Hybrid);
        combat.NaturalReachFeet += 5;
        Dirty(uid, combat);
        var larger = (CFSize) Math.Min((int) CFSize.Gargantuan, (int) combat.Size + 1);
        _sizes.SetSize(uid, combat, larger, scaleSprite: true);
        _popup.PopupEntity(Loc.GetString(cursed ? "cf-moon-rampage" : "cf-moon-frenzy"), uid, uid);
    }

    private void Restore(EntityUid uid, CFMoonBodyComponent body, CFTimeComponent clock, bool fatigue)
    {
        RemComp<CFMoonFrenzyComponent>(uid);
        if (body.Cursed)
        {
            RemComp<CFMoonRampageComponent>(uid);
            RemComp<CFWerewolfComponent>(uid);
            if (body.PausedBrain)
                _driver.Resume(uid);
        }
        else if (TryComp(uid, out CFWerewolfComponent? wolf))
            _wolves.SetShape(uid, wolf, CFWerewolfShape.Human);

        if (TryComp(uid, out CFCombatantComponent? combat))
        {
            combat.NaturalReachFeet = body.OriginalReach;
            Dirty(uid, combat);
            _sizes.SetSize(uid, combat, body.OriginalSize);
        }

        if (TryComp(uid, out CFBodySizeComponent? appearance))
        {
            appearance.Height = body.Height;
            appearance.Width = body.Width;
            Dirty(uid, appearance);
        }

        RemComp<CFMoonBodyComponent>(uid);
        if (fatigue)
        {
            var hours = _random.Next(1, 5) + _random.Next(1, 5);
            _conditions.ApplyCondition(uid, CFConditionKind.Fatigued, 1, hours * 3600f * clock.RealSecondsPerInGameSecond, uid, 0);
            _popup.PopupEntity(Loc.GetString("cf-moon-dawn"), uid, uid);
        }
    }

    private void Rampage(EntityUid uid, CFMoonBodyComponent body)
    {
        if (_conditions.CannotActHostile(uid) || _conditions.IsProne(uid))
            return;

        var here = _transform.GetMapCoordinates(uid);
        EntityUid? prey = null;
        var nearest = 12f;
        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(here, nearest))
        {
            // The curse never bypasses party, PvP or protected NPC rules.
            if (!_mobs.IsAlive(other) || !_factions.CanHarm(uid, other))
                continue;
            var distance = Vector2.Distance(here.Position, _transform.GetWorldPosition(other));
            if (distance >= nearest || !_interaction.InRangeUnobstructed(uid, other, nearest))
                continue;
            prey = other;
            nearest = distance;
        }

        if (prey is not { } target)
            return;

        if (_sizes.InReach(uid, target))
        {
            if (_pool.CanAffordActions(uid, 1) && _pool.TrySpendActions(uid, 1))
            {
                body.StrideFeet = 0;
                _strikes.PerformStrike(uid, target, _strikes.UnarmedStats(uid), uid, melee: true,
                    resolved: (_, damage) =>
                    {
                        if (damage > 0 && _mobs.IsAlive(target))
                            new CFWerewolfBiteEffect().Apply(EntityManager, new CFEffectArgs
                            {
                                User = uid,
                                Target = target,
                                Source = uid,
                                Position = Transform(target).Coordinates,
                            });
                    });
            }
            return;
        }

        if (_conditions.Has(uid, CFConditionKind.Immobilized) || Transform(uid).Anchored
            || !_steering.TryLureStep(uid, target, out var next))
            return;

        if (body.StrideFeet < 5)
        {
            if (!_pool.CanAffordActions(uid, 1) || !_pool.TrySpendActions(uid, 1))
                return;
            body.StrideFeet = 25;
        }

        body.StrideFeet -= 5;
        _transform.SetMapCoordinates(uid, next);
    }
}
