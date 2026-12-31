using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Carpfinder 2e dying / wounded / recovery checks, mapped onto SS14 Critical / Dead.
/// </summary>
public sealed partial class CFDyingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private CFConditionSystem _conditions = default!;

    public override void Update(float frameTime)
    {
        // Game tick, not a physics substep. Only creatures that still have the dying condition are checked,
        // and each one at most once per recovery interval.
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFDyingTrackerComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out var tracker, out var combatant))
        {
            if (combatant.Dying <= 0)
            {
                RemCompDeferred<CFDyingTrackerComponent>(uid);
                continue;
            }

            if (_conditions.Petrified(uid))
            {
                tracker.NextRecoveryCheck += TimeSpan.FromSeconds(frameTime);
                continue;
            }

            if (now < tracker.NextRecoveryCheck)
                continue;

            tracker.NextRecoveryCheck = now + TimeSpan.FromSeconds(CFDyingTrackerComponent.RecoveryIntervalSeconds);
            Dirty(uid, tracker);
            AttemptRecoveryCheck(uid, combatant);
        }

        UpdateDowned(frameTime);
    }

    /// <summary>
    /// Stock revive heals SS14 damage and sets the mob Alive, but leaves Carpfinder HP at 0.
    /// That kept the creature "down", so flanking never applied again.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnRejuvenate(Entity<CFCombatantComponent> ent, ref RejuvenateEvent args)
    {
        if (!_net.IsServer)
            return;

        ent.Comp.Dying = 0;
        ent.Comp.CurrentHp = Math.Max(1, ent.Comp.MaxHp);
        Dirty(ent.Owner, ent.Comp);
        RemComp<CFDyingTrackerComponent>(ent.Owner);

        var revived = new CFCombatantRevivedEvent();
        RaiseLocalEvent(ent.Owner, ref revived);
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFCombatantComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        // Stabilize is only for the dying condition — never for the fully dead.
        if (!CanStabilize(ent.Owner, ent.Comp))
            return;

        if (!TryComp(args.User, out CFAbilityScoreComponent? healerAbilities)
            || !TryComp(args.User, out CFCombatantComponent? healerCombat))
            return;

        var user = args.User;
        var target = ent.Owner;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("cf-combat-stabilize-verb"),
            Act = () => AttemptStabilize(user, target, healerAbilities, healerCombat),
            Priority = 2,
        });
    }

    /// <summary>
    /// True while the creature has the PF2e dying condition (0 HP, not yet dead).
    /// Dead creatures need Raise Dead / Resurrect — Stabilize does nothing.
    /// </summary>
    public bool CanStabilize(EntityUid target, CFCombatantComponent? combatant = null)
    {
        if (!Resolve(target, ref combatant, logMissing: false))
            return false;

        if (combatant.Dying <= 0 || combatant.CurrentHp > 0)
            return false;

        if (_mobState.IsDead(target))
            return false;

        return true;
    }

    /// <summary>
    /// The stabilize spell: a dying creature wakes at 1 HP, with no check and no wounded.
    /// PF2e leaves it unconscious at 0 HP. CF changes that for balance.
    /// </summary>
    public void Stabilize(EntityUid target, EntityUid? healer = null)
    {
        if (!TryComp(target, out CFCombatantComponent? combat) || !CanStabilize(target, combat))
            return;

        ReviveAtOneHitPoint(target, combat, healer, gainWounded: false);
        _popup.PopupEntity(Loc.GetString("cf-spell-stabilize"), target);
    }

    /// <summary>
    /// Nonlethal damage brought the creature to 0 HP: it is unconscious but not dying. A player character wakes by
    /// itself after <see cref="NonlethalSeconds"/>.
    /// Call after <see cref="KnockOut"/>.
    /// </summary>
    public void KnockOutNonlethal(EntityUid target, CFCombatantComponent combatant)
    {
        combatant.Dying = 0;
        Dirty(target, combatant);
        RemComp<CFDyingTrackerComponent>(target);

        var downed = EnsureComp<CFDownedComponent>(target);
        downed.Since = _timing.CurTime;
        downed.Nonlethal = true;
    }

    /// <summary>
    /// First time reduced to 0 HP: unconscious + dying (1, or 2 on critical), plus wounded.
    /// False if a reaction kept the creature up instead.
    /// </summary>
    public bool KnockOut(
        EntityUid target,
        CFCombatantComponent combatant,
        bool fromCriticalHit,
        EntityUid? origin = null)
    {
        // End It! asks whether the squad dropped an enemy lately.
        if (origin is { } attacker && TryComp(attacker, out CFCombatOptionsComponent? attackerOptions))
            attackerOptions.LastDroppedEnemyAt = _timing.CurTime;

        combatant.CurrentHp = 0;
        if (combatant.DiesAtZeroHp && !EntityManager.System<CFFastHealingSystem>().Active(target))
        {
            if (EntityManager.System<CFWarbandSystem>().TryFerocity(target, combatant))
            {
                SyncHealthBar(target, combatant);
                return false;
            }

            Die(target, combatant, origin);
            return true;
        }

        if (_reactions.TrySurviveDrop(target, combatant))
            return false;

        var dying = fromCriticalHit ? 2 : 1;
        dying += combatant.Wounded;
        if (SetDying(target, combatant, dying, origin, knockedOut: true))
            return false;

        SyncSs14Critical(target, origin);
        _reactions.AnswerAllyDropped(target);
        PopupPvs(Loc.GetString("cf-combat-dying-gain", ("value", combatant.Dying)), target, PopupType.MediumCaution);
        return true;
    }

    /// <summary>
    /// Damage while already at 0 HP: increase dying (crit +2), or gain dying 1 if stabilized.
    /// </summary>
    public void ApplyDamageWhileDown(
        EntityUid target,
        CFCombatantComponent combatant,
        bool criticalHit,
        EntityUid? origin = null)
    {
        // A body cannot be dying again: that put the dead back into critical.
        if (combatant.CurrentHp > 0 || _mobState.IsDead(target))
            return;

        if (combatant.Dying <= 0)
        {
            // Stabilized / unconscious at 0 HP — taking damage puts you back into dying.
            var dying = 1 + combatant.Wounded;
            if (SetDying(target, combatant, dying, origin, knockedOut: false))
                return;

            SyncSs14Critical(target, origin);
            PopupPvs(Loc.GetString("cf-combat-dying-gain", ("value", combatant.Dying)), target, PopupType.MediumCaution);
            return;
        }

        var increase = criticalHit ? 2 : 1;
        if (SetDying(target, combatant, combatant.Dying + increase, origin, knockedOut: false))
            return;

        PopupPvs(Loc.GetString("cf-combat-dying-increase", ("value", combatant.Dying)), target, PopupType.MediumCaution);
    }

    /// <summary>
    /// Restore CF hit points and heal the same amount across all SS14 damage types evenly.
    /// At 1+ CF HP, clears dying and ensures the mob is Alive (pulls under Critical if needed).
    /// Does nothing to fully dead creatures (use Raise Dead / Resurrect for that).
    /// </summary>
    /// <param name="voidHealing">Void energy (Harm), the only healing a creature with void healing takes.</param>
    public void RestoreHitPoints(EntityUid target, int amount, EntityUid? healer = null, bool voidHealing = false)
    {
        if (amount <= 0 || _conditions.Petrified(target) || _conditions.ImmuneToHealing(target)
            || HasComp<CFVoidHealingComponent>(target) != voidHealing)
            return;

        // Healing / potions cannot revive the dead.
        if (_mobState.IsDead(target))
            return;

        var healedCf = 0;
        if (TryComp(target, out CFCombatantComponent? combatant))
        {
            var wasDown = combatant.CurrentHp <= 0;
            var before = combatant.CurrentHp;
            combatant.CurrentHp = Math.Min(combatant.MaxHp, combatant.CurrentHp + amount);
            healedCf = combatant.CurrentHp - before;
            Dirty(target, combatant);

            if (wasDown && combatant.CurrentHp >= 1)
            {
                LoseDying(target, combatant, gainWounded: true);
                PopupPvs(Loc.GetString("cf-combat-dying-healed"), target, PopupType.Medium);
            }
        }

        // A combatant's bar is a mirror of its hit points, so it is written again from them, which also clears any
        // stock damage that was left on it. Stock healing of it would come back as CF healing (CFStockDamageSystem).
        if (combatant != null)
        {
            if (combatant.CurrentHp >= 1)
                EnsureConsciousSs14(target, healer);
        }
        else if (TryComp(target, out DamageableComponent? damageable))
        {
            // Distribute the rolled heal across Blunt/Slash/Piercing/Poison/etc.
            _damageable.HealEvenly((target, damageable), -amount, origin: healer);
        }

        if (healer is { } from)
            _rolls.Healed(target, healedCf, from);
    }

    /// <summary>A long rest: full hit points and no wounded. The dead and dying get nothing.</summary>
    public void RestoreFully(EntityUid target)
    {
        if (TryComp(target, out CFCombatOptionsComponent? options) && options.ToughToKillUsed)
        {
            options.ToughToKillUsed = false;
            Dirty(target, options);
        }

        if (!TryComp(target, out CFCombatantComponent? combat) || !_mobState.IsAlive(target))
            return;

        combat.CurrentHp = combat.MaxHp;
        combat.Wounded = 0;
        Dirty(target, combat);
        SyncSs14FromHp(target, combat);
    }

    /// <summary>
    /// Medicine Stabilize — on success, clears dying, sets CF HP to 1, wipes SS14 damage, and wakes Alive.
    /// (SS14 crit thresholds don't model "unconscious at 0 HP", so we revive to 1 HP instead.)
    /// </summary>
    public void AttemptStabilize(
        EntityUid healer,
        EntityUid target,
        CFAbilityScoreComponent healerAbilities,
        CFCombatantComponent healerCombat)
    {
        if (!_net.IsServer)
            return;

        if (!TryComp(target, out CFCombatantComponent? patient) || !CanStabilize(target, patient))
        {
            if (_mobState.IsDead(target))
            {
                _popup.PopupEntity(
                    Loc.GetString("cf-combat-stabilize-dead"),
                    healer,
                    healer,
                    PopupType.SmallCaution);
            }

            return;
        }

        var bonus = CFDefense.SkillModifier(
            _prototypes,
            healerCombat,
            healerAbilities,
            "Medicine",
            CFAbility.Wisdom,
            _bonuses.Total(healer, CFBonusStat.SkillChecks, skill: "Medicine"));
        var dc = CFDyingTrackerComponent.BaseStabilizeDc + patient.Dying;
        var d20 = _random.Next(1, 21);
        var degree = _rolls.RollCheck(healer, "cf-log-stabilize", bonus, dc, d20);
        var total = d20 + bonus;

        _popup.PopupEntity(
            Loc.GetString("cf-combat-stabilize-roll",
                ("d20", d20),
                ("mod", CFSkills.FormatSigned(bonus)),
                ("total", total),
                ("dc", dc)),
            healer,
            healer);

        if (degree is CFDegree.Success or CFDegree.CriticalSuccess)
        {
            ReviveAtOneHitPoint(target, patient, healer);
            PopupPvs(Loc.GetString("cf-combat-stabilize-success"), target, PopupType.Medium);
        }
        else
        {
            _popup.PopupEntity(
                Loc.GetString("cf-combat-stabilize-failure"),
                healer,
                healer,
                PopupType.SmallCaution);
        }
    }

    /// <summary>
    /// Clear dying, set CF HP to 1, wipe SS14 damage/bleed, and force Alive.
    /// Refuses fully dead targets.
    /// </summary>
    public void ReviveAtOneHitPoint(
        EntityUid target,
        CFCombatantComponent combatant,
        EntityUid? healer = null,
        bool gainWounded = true)
    {
        if (_mobState.IsDead(target))
            return;

        LoseDying(target, combatant, gainWounded);
        combatant.CurrentHp = 1;
        Dirty(target, combatant);

        ClearSs14Trauma(target);
        ForceAlive(target, healer);
    }

    /// <summary>
    /// Brings a dead creature back to life, or one at the point of death back from it: no dying, no wounded, full Hit
    /// Points or 1, the stock damage cleared. Does nothing to a creature that is alive and well.
    /// </summary>
    public void Resurrect(EntityUid target, bool fullHp, EntityUid? healer = null)
    {
        if (!TryComp(target, out CFCombatantComponent? combatant))
            return;

        if (!_mobState.IsDead(target) && combatant.CurrentHp > 0)
            return;

        combatant.Dying = 0;
        combatant.Wounded = 0;
        combatant.CurrentHp = fullHp ? Math.Max(1, combatant.MaxHp) : 1;
        Dirty(target, combatant);
        RemCompDeferred<CFDyingTrackerComponent>(target);

        ClearSs14Trauma(target);
        ForceAlive(target, healer);
        SyncSs14FromHp(target, combatant);

        var revived = new CFCombatantRevivedEvent();
        RaiseLocalEvent(target, ref revived);
    }

    public bool IsDown(CFCombatantComponent combatant) => combatant.CurrentHp <= 0;

    public bool IsDying(CFCombatantComponent combatant) => combatant.Dying > 0;

    /// <summary>The dying value this creature dies at.</summary>
    public int DeathValue(EntityUid uid)
    {
        // Doomed brings death that much closer, but never to before dying 1.
        return Math.Max(1, CFDyingTrackerComponent.DeathValue
                           + (CompOrNull<CFCombatOptionsComponent>(uid)?.Diehard == true ? 1 : 0)
                           - _conditions.Value(uid, CFConditionKind.Doomed));
    }

    /// <summary>The DC of this creature's next recovery check.</summary>
    public int RecoveryDc(EntityUid uid, CFCombatantComponent combatant)
    {
        var options = CompOrNull<CFCombatOptionsComponent>(uid);
        return CFDyingTrackerComponent.BaseRecoveryDc
               + (options?.NineLives == true ? 0 : combatant.Dying)
               - (options?.Toughness == true ? 1 : 0)
               - (options?.DefyDeath == true ? 1 : 0);
    }

    private void AttemptRecoveryCheck(EntityUid uid, CFCombatantComponent combatant)
    {
        var dc = RecoveryDc(uid, combatant);
        var d20 = _random.Next(1, 21);
        var degree = _rolls.RollCheck(uid, "cf-log-recovery", 0, dc, d20);

        var delta = degree switch
        {
            CFDegree.CriticalSuccess => -2,
            CFDegree.Success => -1,
            CFDegree.Failure => 1,
            CFDegree.CriticalFailure => 2,
            _ => 0,
        };

        PopupPvs(
            Loc.GetString("cf-combat-recovery-roll",
                ("d20", d20),
                ("dc", dc),
                ("result", Loc.GetString($"cf-combat-recovery-{DegreeKey(degree)}"))),
            uid,
            PopupType.Medium);

        if (SetDying(uid, combatant, combatant.Dying + delta, origin: null, knockedOut: false))
            return;

        if (combatant.Dying <= 0)
        {
            // Recovery stabilized — revive at 1 HP so SS14 leaves Critical.
            ReviveAtOneHitPoint(uid, combatant);
            PopupPvs(Loc.GetString("cf-combat-recovery-stabilize"), uid, PopupType.Medium);
        }
    }

    /// <returns>True when the value would have killed and something saved the creature at the last moment.</returns>
    private bool SetDying(
        EntityUid target,
        CFCombatantComponent combatant,
        int value,
        EntityUid? origin,
        bool knockedOut)
    {
        // Tough to Kill: once a day, the first time dying would reach 3 or more, it stays at 2.
        if (value >= 3
            && TryComp(target, out CFCombatOptionsComponent? options)
            && options.ToughToKill
            && !options.ToughToKillUsed)
        {
            value = 2;
            options.ToughToKillUsed = true;
            Dirty(target, options);
            PopupPvs(Loc.GetString("cf-combat-tough-to-kill"), target, PopupType.Medium);
        }

        var deathValue = DeathValue(target);
        if (value >= deathValue && EntityManager.System<CFFastHealingSystem>().Active(target))
            value = deathValue - 1;

        var before = combatant.Dying;
        combatant.Dying = Math.Max(0, value);
        Dirty(target, combatant);

        if (combatant.Dying >= deathValue)
            return !Die(target, combatant, origin);

        if (combatant.Dying > 0)
        {
            if (combatant.Dying != before)
                _rolls.Dying(target, combatant.Dying);

            var tracker = EnsureComp<CFDyingTrackerComponent>(target);
            if (knockedOut || tracker.NextRecoveryCheck == default)
            {
                tracker.NextRecoveryCheck = _timing.CurTime
                    + TimeSpan.FromSeconds(CFDyingTrackerComponent.RecoveryIntervalSeconds);
                Dirty(target, tracker);
            }
        }
        else
        {
            RemCompDeferred<CFDyingTrackerComponent>(target);
        }

        return false;
    }

    private void LoseDying(EntityUid target, CFCombatantComponent combatant, bool gainWounded)
    {
        // PF2e: anytime you lose dying, gain wounded 1 or increase wounded by 1.
        if (gainWounded)
            combatant.Wounded = combatant.Wounded <= 0 ? 1 : combatant.Wounded + 1;

        combatant.Dying = 0;
        Dirty(target, combatant);
        RemCompDeferred<CFDyingTrackerComponent>(target);
    }

    /// <summary>Kills outright, with no dying track. For effects that say "death".</summary>
    public void Kill(EntityUid target, EntityUid? origin = null)
    {
        if (TryComp(target, out CFCombatantComponent? combatant))
            Die(target, combatant, origin);
    }

    /// <summary>
    /// Leaves a creature one step from death, unconscious and rolling to recover. For whoever answers
    /// <see cref="CFAboutToDieEvent"/> without putting it back on its feet (a delaying aeon stone).
    /// </summary>
    public void HoldAtDeathsDoor(EntityUid target, CFCombatantComponent combatant)
    {
        combatant.CurrentHp = 0;
        combatant.Dying = Math.Max(1, DeathValue(target) - 1);
        Dirty(target, combatant);
        EnsureComp<CFDyingTrackerComponent>(target).NextRecoveryCheck = _timing.CurTime
            + TimeSpan.FromSeconds(CFDyingTrackerComponent.RecoveryIntervalSeconds);
        SyncSs14Critical(target, null);
    }

    /// <returns>False when something saved the creature at the last moment.</returns>
    private bool Die(EntityUid target, CFCombatantComponent combatant, EntityUid? origin)
    {
        // A last chance, such as a worn Resurrection Gem. Whoever cancels has already set the creature on its feet.
        var last = new CFAboutToDieEvent(origin);
        RaiseLocalEvent(target, ref last);
        if (last.Cancelled)
            return false;

        // Clear dying — the creature is dead, not dying. Stabilize must not apply.
        combatant.Dying = 0;
        combatant.CurrentHp = 0;
        Dirty(target, combatant);
        RemCompDeferred<CFDyingTrackerComponent>(target);

        SyncSs14Dead(target, origin);
        _rolls.Died(target, origin);
        PopupPvs(Loc.GetString("cf-combat-dying-death"), target, PopupType.LargeCaution);

        if (combatant.DiesAtZeroHp && origin is { } killer && killer != target)
        {
            var defeated = new CFCreatureDefeatedEvent(killer, combatant.Level);
            RaiseLocalEvent(target, ref defeated);
        }

        return true;
    }

    private void PopupPvs(string message, EntityUid target, PopupType type)
    {
        _popup.PopupEntity(message, target, Filter.Pvs(target), recordReplay: true, type);
    }

    private void WakeAlive(EntityUid target, EntityUid? origin)
    {
        // Full revive (stabilize): wipe SS14 damage/bleed so MobThresholds can't keep them Critical.
        ClearSs14Trauma(target);
        ForceAlive(target, origin);
    }

    /// <summary>
    /// After partial healing, rewrite the SS14 bar from remaining CF HP so MobThresholds cannot leave them Critical.
    /// </summary>
    private void EnsureConsciousSs14(EntityUid target, EntityUid? origin)
    {
        if (TryComp(target, out CFCombatantComponent? combatant))
            SyncSs14FromHp(target, combatant);

        ForceAlive(target, origin);
    }

    /// <summary>
    /// Clears Damageable + stops Bloodstream bleeding (and tops blood back up).
    /// Damage alone does not stop puddle bleeding.
    /// </summary>
    private void ClearSs14Trauma(EntityUid target)
    {
        if (TryComp(target, out DamageableComponent? damageable))
            _damageable.ClearAllDamage((target, damageable));

        if (!TryComp(target, out BloodstreamComponent? blood))
            return;

        if (blood.BleedAmount > 0)
            _bloodstream.TryModifyBleedAmount((target, blood), -blood.BleedAmount);

        // Refill so bloodloss damage doesn't immediately put them back under.
        _bloodstream.TryModifyBloodLevel((target, blood), blood.BloodReferenceSolution.Volume);
    }

    private void ForceAlive(EntityUid target, EntityUid? origin)
    {
        if (TryComp(target, out MobStateComponent? mob) && mob.CurrentState != MobState.Alive)
            _mobState.ChangeMobState(target, MobState.Alive, mob, origin);
    }

    private void SyncSs14Critical(EntityUid target, EntityUid? origin)
    {
        if (!TryComp(target, out MobStateComponent? mob))
            return;

        // Put damage just at the Critical threshold so MobThresholds agrees with Critical.
        if (_mobThresholds.TryGetThresholdForState(target, MobState.Critical, out var crit) && crit != null)
        {
            var amount = crit.Value;
            if (_mobThresholds.TryGetThresholdForState(target, MobState.Dead, out var dead)
                && dead != null
                && dead.Value <= amount)
                amount = FixedPoint2.Max(FixedPoint2.Zero, dead.Value - FixedPoint2.Epsilon);

            SetSs14Damage(target, amount);
        }

        if (mob.CurrentState != MobState.Critical)
            _mobState.ChangeMobState(target, MobState.Critical, mob, origin);
    }

    private void SyncSs14Dead(EntityUid target, EntityUid? origin)
    {
        if (!TryComp(target, out MobStateComponent? mob))
            return;

        if (_mobThresholds.TryGetThresholdForState(target, MobState.Dead, out var dead) && dead != null)
            SetSs14Damage(target, dead.Value);

        if (mob.CurrentState != MobState.Dead)
            _mobState.ChangeMobState(target, MobState.Dead, mob, origin);
    }

    /// <summary>
    /// Rewrite the SS14 bar from remaining CF HP. Conscious creatures stay under the Critical threshold.
    /// </summary>
    public void SyncHealthBar(EntityUid target, CFCombatantComponent combatant)
    {
        if (combatant.CurrentHp <= 0)
            return;

        SyncSs14FromHp(target, combatant);
    }

    private void SyncSs14FromHp(EntityUid target, CFCombatantComponent combatant)
    {
        if (!_mobThresholds.TryGetThresholdForState(target, MobState.Critical, out var crit) || crit == null)
            return;

        // Map missing CF HP onto damage below the crit threshold while conscious.
        FixedPoint2 desired;
        if (combatant.MaxHp <= 0)
            desired = FixedPoint2.Zero;
        else
        {
            var missing = combatant.MaxHp - combatant.CurrentHp;
            desired = crit.Value * missing / combatant.MaxHp;
            if (desired >= crit.Value)
                desired = crit.Value - FixedPoint2.Epsilon;
        }

        SetSs14Damage(target, FixedPoint2.Max(FixedPoint2.Zero, desired));
    }

    /// <summary>
    /// Replace SS14 damage with one Blunt value. The bar is a mirror of CF HP, not a sum of old damage.
    /// </summary>
    private void SetSs14Damage(EntityUid target, FixedPoint2 amount)
    {
        if (!TryComp(target, out DamageableComponent? damageable))
            return;

        var spec = new DamageSpecifier();
        if (amount > FixedPoint2.Zero)
            spec.DamageDict["Blunt"] = amount;

        _damageable.SetDamage((target, damageable), spec);
    }

    private static string DegreeKey(CFDegree degree) => degree switch
    {
        CFDegree.CriticalSuccess => "crit-success",
        CFDegree.Success => "success",
        CFDegree.Failure => "failure",
        CFDegree.CriticalFailure => "crit-failure",
        _ => "failure",
    };
}

/// <summary>
/// Raised on a creature the moment before it dies. A handler that sets <see cref="Cancelled"/> has saved it, and has
/// already put it back on its feet (<see cref="CFDyingSystem.Resurrect"/>).
/// </summary>
[ByRefEvent]
public record struct CFAboutToDieEvent(EntityUid? Origin, bool Cancelled = false);

/// <summary>
/// Raised after a rejuvenate or a resurrection restores this creature's Carpfinder hit points.
/// </summary>
[ByRefEvent]
public readonly record struct CFCombatantRevivedEvent;

/// <summary>
/// Raised on anything that loses hit points to <see cref="Source"/>. CF writes hit points itself, so the stock
/// damage events never say who did it.
/// </summary>
[ByRefEvent]
public readonly record struct CFDamagedEvent(
    EntityUid Source,
    int Amount,
    string? DamageType = null,
    bool CriticalHit = false,
    bool Persistent = false,
    bool Attack = false);

/// <summary>Raised on a monster when <see cref="Killer"/> brings it to 0 HP. The server awards XP for it.</summary>
[ByRefEvent]
public readonly record struct CFCreatureDefeatedEvent(EntityUid Killer, int Level);
