using System.Numerics;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Items;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Surfaces;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Items;

/// <summary>What the named wands do beyond casting their spell: Shardstorm, Legerdemain, Teeming Ghosts and Hopeless Night.</summary>
public sealed partial class CFWandEffectSystem : EntitySystem
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <summary>A creature in a fight is harder to charm away from it.</summary>
    private const int FightingBonus = 4;

    private static readonly EntProtoId Glow = "CFLimelightGlow";
    private static readonly EntProtoId NightMarker = "CFHopelessNightMarker";
    private static readonly ProtoId<CFSurfaceGasPrototype> Darkness = "CFDarkness";
    private static readonly ProtoId<CFSurfaceGasPrototype> DeepDarkness = "CFDeepDarkness";
    private static readonly HashSet<ProtoId<CFTraitPrototype>> LimelightTraits = new() { "Emotion", "Illusion", "Light", "Magical", "Mental", "Visual" };
    private static readonly HashSet<ProtoId<CFTraitPrototype>> NightTraits = new() { "Darkness", "Emotion", "Fear", "Magical", "Mental" };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFFightSystem _fights = default!;
    [Dependency] private CFLightSystem _light = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;
    [Dependency] private CFSurfaceReactionSystem _surfaces = default!;
    [Dependency] private CFTemporaryHpSystem _tempHp = default!;

    private readonly List<Entity<MobStateComponent>> _near = new();

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFWandFollowUpComponent> ent, ref ActionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var item = CompOrNull<ActionComponent>(ent)?.Container;
        var ready = ent.Comp.Needs switch
        {
            CFWandFollowUp.AfterCast => TryComp(item, out CFSpellItemComponent? wand) && wand.CastAt != TimeSpan.MinValue && _timing.CurTime - wand.CastAt <= Round,
            _ => GhostSource(ent, args.User) != null,
        };
        if (ready)
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString(ent.Comp.Needs == CFWandFollowUp.AfterCast ? "cf-wand-needs-cast" : "cf-wand-needs-ghosts");
    }

    /// <summary>The user's temporary Hit Points, if a spell of this action's wand gave them.</summary>
    private string? GhostSource(EntityUid action, EntityUid user)
    {
        if (CompOrNull<ActionComponent>(action)?.Container is not { } item
            || !TryComp(item, out CFSpellItemComponent? wand)
            || !TryComp(user, out CFCombatantComponent? combat)
            || combat.TemporaryHp <= 0)
        {
            return null;
        }

        foreach (var spell in wand.ActionEntities)
        {
            if (spell is { } uid && combat.TemporaryHpSource == $"effect:{uid}")
                return combat.TemporaryHpSource;
        }

        return null;
    }

    [SubscribeLocalEvent]
    private void OnTrick(ref CFWandTrickEvent args)
    {
        switch (args.Effect)
        {
            case CFLimelightEffect limelight:
                StartLimelight(args.User, limelight.Feet, args.Dc);
                break;
            case CFLooseGhostsEffect when args.Target is { } target:
                LooseGhosts(args.User, args.Action, target);
                break;
            case CFDarknessEffect dark when args.Position is { } at:
                StartDarkness(args.User, at, dark, args.Rank);
                break;
        }
    }

    #region Shardstorm

    [SubscribeLocalEvent]
    private void OnShardsCast(Entity<CFShardstormSpellComponent> ent, ref CFItemSpellCastEvent args)
    {
        var storm = EnsureComp<CFShardstormComponent>(args.Caster);
        storm.Action = ent;
        storm.Wand = args.Item;
        storm.Next = _timing.CurTime + Round;
        storm.Until = _timing.CurTime + Minute;
    }

    /// <summary>One bolt at the nearest enemy the spell could be cast at.</summary>
    private void FireShard(EntityUid user, CFShardstormComponent storm)
    {
        var here = _transform.GetMapCoordinates(user);
        var reach = (CompOrNull<CFTargetingComponent>(storm.Action)?.RangeFeet ?? 120) / CFMelee.FeetPerTile;
        _space.GetEntitiesInRadius(here, reach, _near);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var (uid, _) in _near)
        {
            if (uid == user || !_mobState.IsAlive(uid) || _factions.GetAlliance(user, uid) != CFAlliance.Opposition)
                continue;

            var distance = (_transform.GetWorldPosition(uid) - here.Position).LengthSquared();
            if (distance >= best || !_effects.CanTarget(storm.Action, user, uid) || !_effects.InRange(storm.Action, user, uid))
                continue;

            best = distance;
            nearest = uid;
        }

        if (nearest is { } target)
            _effects.LaunchBolts(storm.Action, user, target, 1);
    }

    #endregion

    #region Limelight

    private void StartLimelight(EntityUid user, int feet, int dc)
    {
        EndLimelight(user);
        var light = EnsureComp<CFLimelightComponent>(user);
        light.Glow = SpawnAttachedTo(Glow, new EntityCoordinates(user, Vector2.Zero));
        light.Next = _timing.CurTime + Round;
        light.Until = _timing.CurTime + Minute;
        _light.Forget();

        var here = _transform.GetMapCoordinates(user);
        _space.GetEntitiesInRadius(here, feet / CFMelee.FeetPerTile + CFSpatialQuerySystem.BodyRadius, _near);
        foreach (var (uid, _) in _near.ToArray())
        {
            if (uid == user || TerminatingOrDeleted(uid) || !_mobState.IsAlive(uid)
                || !_factions.CanHarm(user, uid)
                || !_effects.CanReachCreature(user, here, uid)
                || _conditions.IsImmuneToTraits(uid, LimelightTraits))
            {
                continue;
            }

            var against = _fights.IsFighting(uid) ? dc - FightingBonus : dc;
            if (_conditions.RollDefense(uid, CFDefenseType.Will, against, out _, LimelightTraits, user).IsSuccess())
                continue;

            light.Audience.Add(uid);
            _conditions.ApplyCondition(uid, CFConditionKind.Fascinated, 1, (float) Round.TotalSeconds + 1f, user, dc);
        }
    }

    private void KeepLimelight(EntityUid user, CFLimelightComponent light, bool renew)
    {
        if (_timing.CurTime >= light.Until
            || !_mobState.IsAlive(user)
            || CompOrNull<CFStealthComponent>(user)?.Active == true
            || _conditions.Has(user, CFConditionKind.Invisible))
        {
            EndLimelight(user);
            return;
        }

        if (!renew)
            return;

        // Only those still caught: whoever has shaken it off is not caught again.
        light.Next = _timing.CurTime + Round;
        for (var i = light.Audience.Count - 1; i >= 0; i--)
        {
            var uid = light.Audience[i];
            if (TerminatingOrDeleted(uid) || !_conditions.Has(uid, CFConditionKind.Fascinated))
                light.Audience.RemoveAt(i);
            else
                _conditions.ApplyCondition(uid, CFConditionKind.Fascinated, 1, (float) Round.TotalSeconds + 1f, user, 0);
        }
    }

    private void EndLimelight(EntityUid user)
    {
        if (!TryComp(user, out CFLimelightComponent? light))
            return;

        Del(light.Glow);
        RemComp(user, light);
        _light.Forget();
    }

    #endregion

    private void LooseGhosts(EntityUid user, EntityUid action, EntityUid target)
    {
        if (GhostSource(action, user) is not { } source)
            return;

        if (CompOrNull<CFConditionComponent>(target)?.Frightened != 1)
        {
            _popup.PopupEntity(Loc.GetString("cf-wand-ghosts-not-frightened"), user, user);
            return;
        }

        _tempHp.Clear(user, source);
        _conditions.ApplyCondition(target, CFConditionKind.Frightened, 2, (float) Round.TotalSeconds, user, 0);
        _popup.PopupEntity(Loc.GetString("cf-wand-ghosts-loose"), target, PopupType.MediumCaution);
    }

    #region Darkness

    private void StartDarkness(EntityUid user, EntityCoordinates at, CFDarknessEffect dark, int rank)
    {
        _surfaces.ReleaseAround(at, rank >= 4 ? DeepDarkness : Darkness, dark.Feet);
        _light.Forget();
        if (dark.FearDc <= 0)
            return;

        var night = EnsureComp<CFHopelessNightComponent>(SpawnAttachedTo(NightMarker, at));
        night.User = user;
        night.Dc = dark.FearDc;
        night.Radius = dark.Feet / CFMelee.FeetPerTile;
        night.Next = _timing.CurTime + Round;
        night.Until = _timing.CurTime + Minute;
    }

    /// <summary>Every enemy of its caster standing in the dark saves, or is frightened.</summary>
    private void Dread(EntityUid marker, CFHopelessNightComponent night)
    {
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(marker), night.Radius + 1f, _near);
        foreach (var (uid, _) in _near.ToArray())
        {
            if (TerminatingOrDeleted(uid) || uid == night.User || !_mobState.IsAlive(uid)
                || !_surfaces.IsDarkened(Transform(uid).Coordinates)
                || !_factions.CanHarm(night.User, uid)
                || _conditions.IsImmuneToTraits(uid, NightTraits))
            {
                continue;
            }

            var degree = _conditions.RollDefense(uid, CFDefenseType.Will, night.Dc, out _, NightTraits, night.User);
            if (!degree.IsSuccess())
                _conditions.ApplyCondition(uid, CFConditionKind.Frightened, degree == CFDegree.CriticalFailure ? 2 : 1, (float) Round.TotalSeconds, night.User, night.Dc);
        }
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var storms = EntityQueryEnumerator<CFShardstormComponent>();
        while (storms.MoveNext(out var user, out var storm))
        {
            if (now >= storm.Until || !_mobState.IsAlive(user) || TerminatingOrDeleted(storm.Action) || !_hands.IsHolding(user, storm.Wand))
            {
                RemCompDeferred(user, storm);
                continue;
            }

            if (now < storm.Next)
                continue;

            storm.Next = now + Round;
            FireShard(user, storm);
        }

        var lit = EntityQueryEnumerator<CFLimelightComponent>();
        while (lit.MoveNext(out var user, out var light))
        {
            KeepLimelight(user, light, now >= light.Next);
        }

        var nights = EntityQueryEnumerator<CFHopelessNightComponent>();
        while (nights.MoveNext(out var uid, out var night))
        {
            if (now >= night.Until || TerminatingOrDeleted(night.User))
            {
                QueueDel(uid);
                continue;
            }

            if (now < night.Next)
                continue;

            night.Next = now + Round;
            Dread(uid, night);
        }
    }
}
