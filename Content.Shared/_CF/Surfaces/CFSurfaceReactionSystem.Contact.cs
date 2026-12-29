using System.Linq;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// What a surface does to whoever stands in it: friend, foe, and players with PvP off alike. Each kind acts as a creature
/// steps in and then once a round. A creature that is there as the surface appears has a round to get out, since what
/// made the surface has usually just hurt it. The dying are left alone.
/// </summary>
public sealed partial class CFSurfaceReactionSystem
{
    /// <summary>A simple DC for a level 1 character: puddles do not grow with whoever spilled them.</summary>
    private const int Dc = 15;

    private const int ShockDie = 4;
    private const int FireDie = 6;
    private const float OffGuardSeconds = 6f;

    /// <summary>How much faster than its walk a creature has to be going to slip, as for the Grease spell.</summary>
    private const float WalkSlack = 0.3f;

    /// <summary>Past the corner of a tile, so everyone whose centre is on it is found.</summary>
    private const float LookRange = 0.75f;

    private const string FireKind = "Fire";
    private const string ShockKind = "Electricity";
    private const string SlickKind = "Slick";
    private const string ClingKind = "Cling";

    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.1);

    private static readonly HashSet<ProtoId<CFTraitPrototype>> FireTraits = new() { "Fire" };
    private static readonly HashSet<ProtoId<CFTraitPrototype>> ShockTraits = new() { "Electricity" };

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFGlueSystem _glue = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFAreaFillSystem _fills = default!;
    [Dependency] private CFCreatureFlightSystem _flight = default!;

    private readonly HashSet<Entity<MobStateComponent>> _near = new();

    /// <summary>Set while a surface deals its own damage. Never outlives the call.</summary>
    private bool _acting;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        UpdateFires(now);
        UpdateShocks(now);
        UpdateGases(now);
        UpdateLiquids(now);

        var frozen = EntityQueryEnumerator<CFFrozenSurfaceComponent>();
        while (frozen.MoveNext(out var uid, out var ice))
        {
            if (now >= ice.MeltsAt)
                Thaw(uid);
        }
    }

    private void UpdateFires(TimeSpan now)
    {
        // A blast lights new fires, which must not happen while they are being gone through.
        var due = new List<(Entity<CFSurfaceFireComponent> Fire, CFSurfaceBlast Blast)>();
        var fires = EntityQueryEnumerator<CFSurfaceFireComponent>();
        while (fires.MoveNext(out var uid, out var fire))
        {
            if (now >= fire.Until)
            {
                QueueDel(uid);
                continue;
            }

            if (fire.Blast is { } blast && now >= fire.BlastAt)
            {
                fire.Blast = null;
                due.Add(((uid, fire), _prototypes.Index(blast).Blast!));
            }

            if (now < fire.NextCheck)
                continue;

            fire.NextCheck = now + CheckEvery;
            foreach (var creature in Standing(uid))
            {
                Hurt(creature, FireKind, FireKind, FireDie, CFDefenseType.Reflex, FireTraits, fire.Cause);
            }
        }

        foreach (var (fire, blast) in due)
        {
            // One blast can thaw ice that puts out the next fire.
            if (!TerminatingOrDeleted(fire) && !EntityManager.IsQueuedForDeletion(fire))
                Explode(fire, blast);
        }
    }

    private void UpdateShocks(TimeSpan now)
    {
        var shocks = EntityQueryEnumerator<CFElectrifiedSurfaceComponent>();
        while (shocks.MoveNext(out var uid, out var live))
        {
            if (now >= live.Until)
            {
                EndShock((uid, live));
                continue;
            }

            if (now < live.NextCheck)
                continue;

            live.NextCheck = now + CheckEvery;
            foreach (var creature in Standing(uid))
            {
                if (Hurt(creature, ShockKind, ShockKind, ShockDie, CFDefenseType.Fortitude, ShockTraits, live.Cause) is not { } degree
                    || degree.IsSuccess()
                    || TerminatingOrDeleted(creature))
                {
                    continue;
                }

                _conditions.SetOffGuardAll(creature, OffGuardSeconds);
                if (degree == CFDegree.CriticalFailure)
                    _conditions.ApplyCondition(creature, CFConditionKind.Stunned, 1, OffGuardSeconds, live.Cause ?? creature, Dc);
            }
        }
    }

    private void UpdateLiquids(TimeSpan now)
    {
        var puddles = EntityQueryEnumerator<CFHarmfulSurfaceComponent>();
        while (puddles.MoveNext(out var uid, out var harmful))
        {
            if (now < harmful.NextCheck)
                continue;

            harmful.NextCheck = now + CheckEvery;
            foreach (var creature in Standing(uid))
            {
                foreach (var id in harmful.Liquids)
                {
                    var liquid = _prototypes.Index(id);
                    if (liquid.Slick)
                        Slip(uid, creature);

                    if (liquid.Damage is { } type)
                        Hurt(creature, type, type, liquid.DamageDie, liquid.Save, liquid.Traits, null);

                    if (liquid.SlowFeet > 0)
                        Cling(creature, liquid);
                }
            }
        }
    }

    /// <summary>1 die of damage with a basic save. The degree of the save, or null when it did not act this time.</summary>
    private CFDegree? Hurt(
        EntityUid creature,
        string kind,
        string damageType,
        int die,
        CFDefenseType save,
        HashSet<ProtoId<CFTraitPrototype>> traits,
        EntityUid? cause)
    {
        if (!Ready(creature, kind) || _conditions.IsImmuneToTraits(creature, traits))
            return null;

        Wait(creature, kind);
        return Damage(creature, damageType, _random.Next(1, die + 1), save, traits, cause);
    }

    private CFDegree Damage(
        EntityUid creature,
        string damageType,
        int rolled,
        CFDefenseType save,
        HashSet<ProtoId<CFTraitPrototype>> traits,
        EntityUid? cause)
    {
        var degree = _conditions.RollDefense(creature, save, Dc, out _, traits);
        var amount = degree switch
        {
            CFDegree.CriticalSuccess => 0,
            CFDegree.Success => rolled / 2,
            CFDegree.Failure => rolled,
            _ => rolled * 2,
        };

        if (amount <= 0)
        {
            _effects.ShowMiss(creature, damageType);
            return degree;
        }

        var source = cause is { } causer && !TerminatingOrDeleted(causer) ? causer : creature;
        _acting = true;
        try
        {
            _effects.DealDamage(source, creature, amount, damageType, critical: false, area: true);
        }
        finally
        {
            _acting = false;
        }

        return degree;
    }

    /// <summary>
    /// A pool goes off a moment after it caught: everyone near it with nothing solid between, flyers too. A fiery blast
    /// also reaches the floor round it, so one pool of sludge sets off the next.
    /// </summary>
    private void Explode(Entity<CFSurfaceFireComponent> fire, CFSurfaceBlast blast)
    {
        var at = Transform(fire).Coordinates;
        SpawnAttachedTo(blast.Effect, at);
        _audio.PlayPvs(BlastSound, at);

        var tiles = (int) (blast.Feet / CFAreaGrid.FeetPerTile);
        var range = tiles + 0.5f;
        var center = _transform.ToMapCoordinates(at);
        _near.Clear();
        _lookup.GetEntitiesInRange(center, range, _near);
        foreach (var (uid, _) in _near.ToArray())
        {
            if (TerminatingOrDeleted(uid)
                || HasComp<Content.Shared.CF.Classes.CFMirrorImageComponent>(uid)
                || !TryComp(uid, out CFCombatantComponent? combat)
                || combat.CurrentHp <= 0
                || (_transform.GetMapCoordinates(uid).Position - center.Position).Length() > range
                || _conditions.IsImmuneToTraits(uid, blast.Traits)
                || !_interaction.InRangeUnobstructed(center, uid, range))
            {
                continue;
            }

            Damage(uid, blast.Damage, CFEffectSystem.Roll(_random, blast.Dice, blast.Die, 0, false), blast.Save, blast.Traits, fire.Comp.Cause);
        }

        TouchAround(at, blast.Damage, fire.Comp.Cause, tiles);
    }

    private void Cling(EntityUid creature, CFSurfaceLiquidPrototype liquid)
    {
        if (!Ready(creature, ClingKind))
            return;

        Wait(creature, ClingKind);
        var degree = _conditions.RollDefense(creature, CFDefenseType.Reflex, Dc, out _);
        if (degree.IsSuccess())
            return;

        _glue.Glue(creature, liquid.SlowFeet, (float) Round.TotalSeconds, degree == CFDegree.CriticalFailure ? liquid.HoldDc : 0);
        _popup.PopupEntity(Loc.GetString("cf-surface-stuck"), creature, creature, PopupType.SmallCaution);
    }

    private void Slip(EntityUid puddle, EntityUid creature)
    {
        if (!Ready(creature, SlickKind) || _conditions.IsProne(creature) || !TryComp(creature, out PhysicsComponent? body))
            return;

        var walk = CompOrNull<MovementSpeedModifierComponent>(creature)?.CurrentWalkSpeed ?? 2.5f;
        if (body.LinearVelocity.Length() <= walk + WalkSlack || _fills.Holds(puddle))
            return;

        Wait(creature, SlickKind);
        if (_conditions.RollDefense(creature, CFDefenseType.Reflex, Dc, out _).IsSuccess())
            return;

        _conditions.KnockProne(creature);
        _popup.PopupEntity(Loc.GetString("cf-surface-slip"), creature, creature, PopupType.SmallCaution);
    }

    private static IEnumerable<string> KindsOf(CFSurfaceLiquidPrototype liquid)
    {
        if (liquid.Damage is { } damage)
            yield return damage.Id;

        if (liquid.Slick)
            yield return SlickKind;

        if (liquid.SlowFeet > 0)
            yield return ClingKind;
    }

    private bool Ready(EntityUid creature, string kind)
    {
        // Floors and clouds do nothing to a mirror image: its owner stands on their own floor.
        if (HasComp<Content.Shared.CF.Classes.CFMirrorImageComponent>(creature))
            return false;

        return !TryComp(creature, out CFSurfaceContactComponent? contact)
               || !contact.Next.TryGetValue(kind, out var next)
               || _timing.CurTime >= next;
    }

    private void Wait(EntityUid creature, string kind)
    {
        EnsureComp<CFSurfaceContactComponent>(creature).Next[kind] = _timing.CurTime + Round;
    }

    /// <summary>A surface has just appeared here: whoever stands on the tile has a round before it acts on them.</summary>
    private void GiveRound(Entity<MapGridComponent> grid, Vector2i tile, string kind)
    {
        foreach (var creature in Standing(grid, tile))
        {
            Wait(creature, kind);
        }
    }

    private List<EntityUid> Standing(EntityUid surface)
    {
        return TryTile(Transform(surface).Coordinates, out var grid, out var tile) ? Standing(grid, tile) : new List<EntityUid>();
    }

    /// <summary>Creatures on their feet, or knocked prone, whose centre is on the tile. Not the dying, nor what flies over unless asked.</summary>
    private List<EntityUid> Standing(Entity<MapGridComponent> grid, Vector2i tile, bool flying = false)
    {
        var standing = new List<EntityUid>();
        _near.Clear();
        _lookup.GetEntitiesInRange(_transform.ToMapCoordinates(_maps.GridTileToLocal(grid, grid.Comp, tile)), LookRange, _near);
        foreach (var (uid, _) in _near)
        {
            if (TerminatingOrDeleted(uid)
                || HasComp<Content.Shared.CF.Classes.CFMirrorImageComponent>(uid)
                || !TryComp(uid, out CFCombatantComponent? combat)
                || combat.CurrentHp <= 0
                || !flying && (CompOrNull<PhysicsComponent>(uid)?.BodyStatus == BodyStatus.InAir
                    || HasComp<ThrownItemComponent>(uid)
                    || _flight.CanFly(uid))
                || !TryTile(Transform(uid).Coordinates, out var under, out var on)
                || under.Owner != grid.Owner
                || on != tile)
            {
                continue;
            }

            standing.Add(uid);
        }

        return standing;
    }
}
