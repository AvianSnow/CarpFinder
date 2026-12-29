using Content.Server.CF.Character;
using Content.Shared.CF.Actions;
using Content.Shared.Bed.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Spells;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Timing;

namespace Content.Server.CF.Rest;

/// <summary>
/// Falling asleep in a bed is a long rest: hit points and spell slots come back at once. A character cannot get into one
/// with an enemy close by, and has to wait <see cref="Cooldown"/> between them. PF2e's 8 hours and once a day would not
/// fit a game this quick. Sleeping anywhere else restores nothing, so none of this applies there.
/// </summary>
public sealed partial class CFLongRestSystem : EntitySystem
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan BedSleepDuration = TimeSpan.FromSeconds(15);

    /// <summary>How close an enemy has to be to stop a rest, in tiles: 50 feet.</summary>
    public const float EnemyRange = 10f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private Content.Server.CF.Items.CFSpellItemServerSystem _spellItems = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFDailyUseSystem _daily = default!;
    [Dependency] private CFDailyChoiceSystem _dailyChoices = default!;
    [Dependency] private Content.Shared.CF.Combat.CFRuneSystem _runes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFIdentifySystem _identify = default!;
    [Dependency] private Content.Server.CF.Resurrection.CFResurrectionSystem _resurrection = default!;

    private readonly HashSet<Entity<MobStateComponent>> _nearby = new();

    [SubscribeLocalEvent]
    private void OnTryingToSleep(Entity<CFCombatantComponent> ent, ref TryingToSleepEvent args)
    {
        if (!InBed(ent))
            return;

        if (EnemyNear(ent))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("cf-long-rest-enemies"), ent, ent);
        }
        else if (MinutesLeft(ent) is var minutes and > 0)
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("cf-long-rest-cooldown", ("minutes", minutes)), ent, ent);
        }
    }

    [SubscribeLocalEvent]
    private void OnSleepStateChanged(Entity<BuckleComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
        {
            RemComp<CFBedSleepComponent>(ent);
            return;
        }

        if (!InBed(ent) || !_mobState.IsAlive(ent))
            return;

        // Forced sleep (including disconnects) can start while already buckled to a bed.
        if (!_statusEffects.HasEffectComp<ForcedSleepingStatusEffectComponent>(ent))
            EnsureComp<CFBedSleepComponent>(ent).WakeAt = _timing.CurTime + BedSleepDuration;

        // Something that forces sleep skips the attempt above, so this has to ask too.
        if (HasComp<CFCombatantComponent>(ent) && !EnemyNear(ent) && MinutesLeft(ent) <= 0)
            LongRest(ent);
    }

    [SubscribeLocalEvent]
    private void OnUnbuckled(Entity<CFBedSleepComponent> ent, ref UnbuckledEvent args)
    {
        RemComp<CFBedSleepComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var sleepers = EntityQueryEnumerator<CFBedSleepComponent>();
        while (sleepers.MoveNext(out var mob, out var sleep))
        {
            if (_timing.CurTime < sleep.WakeAt)
                continue;

            RemComp<CFBedSleepComponent>(mob);
            // TryWaking also protects a sleeper who acquired forced sleep after going to bed.
            if (InBed(mob) && _mobState.IsAlive(mob) && _sleeping.TryWaking(mob))
                _buckle.Unbuckle(mob, mob);
        }
    }

    /// <summary>Whether a living enemy is close and nothing solid is in the way. A dungeon is full of rooms, so walls count.</summary>
    public bool EnemyNear(EntityUid mob)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(Transform(mob).Coordinates, EnemyRange, _nearby);
        foreach (var other in _nearby)
        {
            if (other.Owner != mob
                && _mobState.IsAlive(other, other.Comp)
                && _factions.GetAlliance(mob, other) == CFAlliance.Opposition
                && _interaction.InRangeUnobstructed(mob, other.Owner, EnemyRange))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whole minutes until the next long rest, rounded up. Zero or less means it can be taken now.</summary>
    public int MinutesLeft(EntityUid mob)
    {
        if (!TryComp(mob, out CFRestCooldownComponent? cooldown))
            return 0;

        return (int) Math.Ceiling((cooldown.ReadyAt - _timing.CurTime).TotalMinutes);
    }

    /// <summary>A bed is whatever stock lets you sleep in: a strap with <see cref="HealOnBuckleComponent"/>.</summary>
    private bool InBed(EntityUid mob)
    {
        return TryComp(mob, out BuckleComponent? buckle)
               && buckle.BuckledTo is { } strap
               && HasComp<HealOnBuckleComponent>(strap);
    }

    public void LongRest(EntityUid mob)
    {
        EnsureComp<CFRestCooldownComponent>(mob).ReadyAt = _timing.CurTime + Cooldown;
        Rest(mob);

        // A companion rests when its master does: it has no bed of its own, and its slots would never come back.
        var companions = EntityQueryEnumerator<CFCompanionComponent>();
        while (companions.MoveNext(out var companion, out var bond))
        {
            if (bond.Summoner == mob && companion != mob)
                Rest(companion);
        }

        // Rebuilding a destroyed innovation takes a day in the rules. Here the night does it, for every kind of pet.
        if (TryComp(mob, out CFExperienceComponent? xp) && xp.Build != null && TryComp(mob, out CFCombatantComponent? combat))
            _spawn.EnsureCompanion(mob, xp.Build, combat.Level);

        _popup.PopupEntity(Loc.GetString("cf-long-rest"), mob, mob);
    }

    /// <summary>What a night gives back: Hit Points, slots, Focus Points and daily uses.</summary>
    private void Rest(EntityUid mob)
    {
        _dying.RestoreFully(mob);
        _reactions.RestoreDaily(mob);
        _daily.Restore(mob);
        if (TryComp(mob, out CFStarOrbComponent? orb))
        {
            orb.Dormant = false;
            EntityManager.System<CFKitsuneSystem>().EnsureOrb(mob, orb);
        }
        RemComp<Content.Server.CF.Actions.CFObjectReadingSpentComponent>(mob);
        _dailyChoices.Apply(mob);
        _runes.RestoreTattoo(mob);
        _identify.ForgetFailures(mob);
        _resurrection.EndSickness(mob);

        if (TryComp(mob, out CFSpellbookComponent? books))
        {
            foreach (var book in books.Entries)
            {
                for (var rank = 0; rank < book.Expended.Count; rank++)
                {
                    book.Expended[rank] = 0;
                }

                CFPreparedSpells.Refresh(book);
            }

            Dirty(mob, books);
        }

        if (TryComp(mob, out CFApparitionsComponent? apparitions))
        {
            for (var rank = 0; rank < apparitions.ApparitionExpended.Count; rank++)
            {
                apparitions.ApparitionExpended[rank] = 0;
            }

            Dirty(mob, apparitions);
        }

        if (TryComp(mob, out CFFocusPoolComponent? pool))
        {
            pool.FocusSpent = 0;
            Dirty(mob, pool);
        }

        _spellItems.Rest(mob);
    }
}
