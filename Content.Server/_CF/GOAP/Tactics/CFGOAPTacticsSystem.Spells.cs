using Content.Shared.CF.Algorithms;
using Content.Server.CF.GOAP.Influence;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Spells;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;

namespace Content.Server.CF.GOAP.Tactics;

/// <summary>
/// One cast a brain could make now: the spell action, the mode picked on its wheel (0 for none), who it is aimed at (none
/// for a spell cast on itself or around it), how many actions it costs and what it is worth per action, where a clean
/// Strike is 1.
/// </summary>
public readonly record struct CFGOAPCastChoice(EntityUid Spell, byte Mode, EntityUid? Target, int Actions, float Value);

/// <summary>
/// What a spell is worth, read from the spell's own data: each effect it would have on each creature it would touch,
/// with the odds of its check, counted for friends and against foes, less what the slot costs. No code per spell.
/// </summary>
public sealed partial class CFGOAPTacticsSystem
{
    /// <summary>How far round itself it looks for someone to cast at, in tiles: 60 feet.</summary>
    private const float CastSearchTiles = 12f;

    /// <summary>What a damage spell is measured against when the caster has no Strike of its own to compare.</summary>
    private const float ReferenceDamage = 6f;

    // A conservative horizon for damage that can end after each tick.
    private const float PersistentRounds = 2f;

    /// <summary>
    /// How badly a creature needs healing by the share of its Hit Points it is missing: 90% missing ≈ 0.95,
    /// 20% missing ≈ 0.1.
    /// </summary>
    private static readonly CFGOAPCurve NeedCurve = new() { Kind = CFGOAPCurveKind.Logistic, Exponent = 1.5f };

    [Dependency] private CFGOAPInfluenceMapSystem _influence = default!;
    [Dependency] private SharedActionsSystem _actionSystem = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSpellSystem _spells = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    /// <summary>How much dearer a slot is while a companion saves its spells, unless a friend is dying.</summary>
    private const float SaveSpellsCost = 4f;

    private readonly List<EntityUid> _castCandidates = new();
    private readonly List<CFGOAPCastChoice> _aidChoices = new();

    /// <summary>Whether some spell it could cast for its friends now is worth at least its tactics' <c>aidAt</c>.</summary>
    public bool FriendsNeedAid(Entity<CFGOAPComponent> ent)
    {
        var tactics = TacticsOf(ent.Comp);
        CastChoices(ent, _aidChoices, alliesOnly: true);
        foreach (var choice in _aidChoices)
        {
            if (choice.Value >= tactics.AidAt)
                return true;
        }

        return false;
    }

    /// <summary>Every cast it could make now, each with its worth. <paramref name="alliesOnly"/> leaves out casts at foes.</summary>
    public void CastChoices(Entity<CFGOAPComponent> ent, List<CFGOAPCastChoice> choices, bool alliesOnly = false)
    {
        choices.Clear();
        var tactics = TacticsOf(ent.Comp);
        var fighting = (ent.Comp.Facts & (ulong) CFGOAPFact.TargetVisible) != 0
                       && ent.Comp.Target is { } foe
                       && !TerminatingOrDeleted(foe);
        Candidates(ent);
        var anyoneDying = _castCandidates.Exists(c => Dying(c) && Friend(ent, c));

        foreach (var action in _actionSystem.GetActions(ent))
        {
            if (!action.Comp.Enabled || !TryComp(action, out CFSpellComponent? spell)
                || _actionSystem.IsCooldownActive(action.Comp)
                || !_spells.HasSlot(ent, (action, spell)))
            {
                continue;
            }

            var cost = SlotCost(ent, tactics, spell, anyoneDying);
            if (TryComp(action, out CFModeChoiceComponent? modes) && modes.Modes.Count > 0)
            {
                var before = modes.Chosen;
                foreach (var mode in modes.Modes)
                {
                    // An area picked on the wheel is not judged yet, nor a mode the caster lacks the feat for.
                    if (mode.AreaShape != null || mode.TargetsObject || !CFModeRequirements.Met(EntityManager, ent, mode))
                        continue;

                    modes.Chosen = mode.Value;
                    var actions = mode.Actions > 0 ? mode.Actions : _pool.ActionCount(action, ent);
                    Judge(ent, action, mode.Value, actions, cost, tactics, fighting, alliesOnly, choices);
                }

                modes.Chosen = before;
                continue;
            }

            Judge(ent, action, 0, _pool.ActionCount(action, ent), cost, tactics, fighting, alliesOnly, choices);
        }
    }

    private void Judge(
        Entity<CFGOAPComponent> ent,
        EntityUid action,
        byte mode,
        int actions,
        float cost,
        CFGOAPTacticsPrototype tactics,
        bool fighting,
        bool alliesOnly,
        List<CFGOAPCastChoice> choices)
    {
        actions = Math.Max(1, actions);

        // Cast on itself, or round itself, as Bless is. An emanation aimed at a point still centres on the caster.
        var emanation = TryComp(action, out CFAreaEffectComponent? shape) && shape.Shape == CFAreaShape.Emanation;
        if (HasComp<WorldTargetActionComponent>(action) && !emanation)
        {
            if (!alliesOnly && fighting && shape != null && ent.Comp.Target is { } aim
                && SafeArea(ent, action, aim))
            {
                var worth = Worth(ent, action, mode, aim, tactics, fighting);
                if (worth > cost)
                    choices.Add(new CFGOAPCastChoice(action, mode, aim, actions, (worth - cost) / actions));
            }
            return;
        }

        if (HasComp<InstantActionComponent>(action) || emanation)
        {
            var total = 0f;
            if (TryComp(action, out CFAreaEffectComponent? area))
            {
                var tiles = Math.Max(1, area.SizeFeet) / 5f;
                foreach (var other in _castCandidates)
                {
                    var touched = other == ent.Owner
                        ? area.IncludeSelf
                        : (_transform.GetWorldPosition(other) - _transform.GetWorldPosition(ent)).Length() <= tiles + 0.5f
                          && PassesArea(ent, other, area.Filter)
                          && (HasComp<CFAreaFillComponent>(action) || HasComp<CFBreathGasComponent>(action)
                              || !_effects.NeedsLineOfEffect(action)
                              || _effects.CanReachCreature(ent, _transform.GetMapCoordinates(ent), other));
                    if (touched)
                        total += Worth(ent, action, mode, other, tactics, fighting);
                }
            }
            else
            {
                total = Worth(ent, action, mode, ent, tactics, fighting);
            }

            if (total > 0f)
                choices.Add(new CFGOAPCastChoice(action, mode, null, actions, (total - cost) / actions));
            return;
        }

        if (!HasComp<EntityTargetActionComponent>(action))
            return;

        foreach (var other in _castCandidates)
        {
            var foe = Foe(ent, other);
            if ((alliesOnly || !fighting) && foe
                || !foe && !Friend(ent, other)
                || !_effects.CanTarget(action, ent, other)
                || !_effects.InRange(action, ent, other)
                || other != ent.Owner && !_examine.InRangeUnOccluded(ent, other, CastSearchTiles))
            {
                continue;
            }

            var worth = Worth(ent, action, mode, other, tactics, fighting);
            if (worth > 0f)
                choices.Add(new CFGOAPCastChoice(action, mode, other, actions, (worth - cost) / actions));
        }
    }

    /// <summary>Aim at the current enemy, checking the same footprint the spell will fill.
    /// Keep known allies and bystanders out of it even when the spell filters them out.</summary>
    private bool SafeArea(Entity<CFGOAPComponent> ent, EntityUid action, EntityUid aim)
    {
        if (!Foe(ent, aim) || !_castCandidates.Contains(aim)
            || !_examine.InRangeUnOccluded(ent, aim, CastSearchTiles)
            || !_effects.CanTarget(action, ent, aim))
            return false;

        var point = _transform.GetMapCoordinates(aim);
        if (!_effects.InRange(action, ent, point)
            || !_effects.AreaTiles(action, ent, point, out var grid, out var tiles)
            || !tiles.Contains(_maps.TileIndicesFor(grid.Owner, grid.Comp, point))
            || !_effects.CreaturesInTiles(action, ent, grid, tiles).Contains(aim))
            return false;

        foreach (var other in _castCandidates)
        {
            if (other == aim || Transform(other).GridUid != grid.Owner
                || other == ent.Owner && !Comp<CFAreaEffectComponent>(action).IncludeSelf)
                continue;

            var location = _transform.GetMapCoordinates(other);
            if (tiles.Contains(_maps.TileIndicesFor(grid.Owner, grid.Comp, location))
                && _factions.GetAlliance(ent, other) != CFAlliance.Opposition)
                return false;
        }

        return true;
    }

    /// <summary>Movement and changing targets can invalidate an aimed spell between planning and casting.</summary>
    public bool CanStillAim(EntityUid caster, EntityUid action, EntityUid target)
    {
        if (!TryComp(caster, out CFGOAPComponent? brain))
            return false;

        Entity<CFGOAPComponent> ent = (caster, brain);
        if (Foe(ent, target) && Worth(ent, action, CompOrNull<CFModeChoiceComponent>(action)?.Chosen ?? 0,
            target, TacticsOf(brain), fighting: true) <= 0f)
            return false;

        if (HasComp<WorldTargetActionComponent>(action))
        {
            Candidates(caster);
            return brain.Target == target && (brain.Facts & (ulong) CFGOAPFact.TargetVisible) != 0
                   && SafeArea(ent, action, target);
        }

        return (Friend(caster, target) || Foe(ent, target) && (brain.Facts & (ulong) CFGOAPFact.TargetVisible) != 0)
               && _effects.CanTarget(action, caster, target)
               && _effects.InRange(action, caster, target)
               && (caster == target || _influence.CanLocate(caster, target)
                   && _examine.InRangeUnOccluded(caster, target, CastSearchTiles));
    }

    private bool PassesArea(EntityUid user, EntityUid other, CFTargetFilter filter)
    {
        return filter switch
        {
            CFTargetFilter.Allies => Friend(user, other),
            CFTargetFilter.Enemies => _factions.CanHarm(user, other),
            _ => true,
        };
    }

    /// <summary>The living, and the dying, it could cast at: itself and every creature near.</summary>
    private void Candidates(EntityUid uid)
    {
        _castCandidates.Clear();
        _castCandidates.Add(uid);
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(uid), CastSearchTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var other in near.List)
        {
            if (other.Owner != uid && !_mobState.IsDead(other) && _influence.CanLocate(uid, other))
                _castCandidates.Add(other);
        }
    }

    /// <summary>
    /// The creature it fights, as its Strikes would: the target its senses chose, and only that one. Another creature it
    /// could harm, a bystander or a foe it has not picked, is neither friend nor foe to its spells.
    /// </summary>
    private bool Foe(Entity<CFGOAPComponent> ent, EntityUid other)
    {
        return other != ent.Owner && other == ent.Comp.Target && _factions.CanHarm(ent, other);
    }

    /// <summary>
    /// Someone it casts for: itself, or one of its own side (its party, its master, its faction's friends). A stranger it
    /// only cannot harm, such as a player with PvP off, is neither friend nor foe.
    /// </summary>
    private bool Friend(EntityUid uid, EntityUid other)
    {
        return other == uid || _factions.GetAlliance(uid, other) == CFAlliance.Party;
    }

    private bool Dying(EntityUid uid)
    {
        return TryComp(uid, out CFCombatantComponent? combat) && combat.Dying > 0;
    }

    /// <summary>What a slot spends: nothing for a cantrip, more for each rank, more again while it saves its spells.</summary>
    private float SlotCost(EntityUid uid, CFGOAPTacticsPrototype tactics, CFSpellComponent spell, bool anyoneDying)
    {
        if (spell.Focus)
            return tactics.FocusCost;

        if (spell.Rank <= 0)
            return 0f;

        var cost = tactics.SlotCost * spell.Rank;
        if (!anyoneDying && CompOrNull<CFCompanionComponent>(uid)?.SaveSpells == true)
            cost *= SaveSpellsCost;

        return cost;
    }

    /// <summary>
    /// What one cast does for or against one creature: every effect it would have, by the odds of its check, counted
    /// up for a friend and down for a foe.
    /// </summary>
    private float Worth(Entity<CFGOAPComponent> ent, EntityUid action, byte mode, EntityUid target, CFGOAPTacticsPrototype tactics, bool fighting)
    {
        if (!TryComp(action, out CFDegreeEffectsComponent? lists))
            return 0f;

        var foe = Foe(ent, target);
        if (!foe && !Friend(ent, target))
            return 0f;

        var check = CompOrNull<CFCheckComponent>(action);
        var args = _effects.BuildArgs(action, ent, target, null, check, out var stats);
        if (target != ent.Owner && _conditions.IsImmuneToTraits(target, args.Traits)
            || _conditions.Deafened(target) && args.Traits.Contains("Auditory"))
            return 0f;

        // Group the twenty possible rolls by degree. Critical riders and basic saves then use
        // exactly the same lists and damage multipliers as the spell itself.
        var attack = args.Defense == CFDefenseType.ArmorClass;
        var rolls = args.Defense != CFDefenseType.None
            && (check?.HarmedBy is not { } energy || CFVitalEnergies.HarmsFor(EntityManager, ent, target, energy));
        Span<int> counts = stackalloc int[4];
        counts.Clear();
        if (rolls)
        {
            var modifier = attack
                ? stats.AttackBonus + (check?.AttackModifier ?? 0) + _bonuses.Total(ent, CFBonusStat.AttackRoll)
                    - _conditions.Frightened(ent)
                : _conditions.DefenseModifier(target, args.Defense, args.Traits);
            var dc = attack
                ? (CompOrNull<CFCombatantComponent>(target)?.ArmorClass ?? 10) + _conditions.ArmorClassModifier(target)
                    + _cover.AcBonus(target, ent, ranged: true) - (check?.TargetAcPenalty ?? 0)
                : stats.Dc;
            var judged = CFGOAPOdds.JudgedDc(modifier, dc, Insight(ent, tactics, Tier(ent)));
            for (var roll = 1; roll <= 20; roll++)
                counts[(int) CFDegrees.DegreeOfSuccess(roll, modifier, judged)]++;
        }
        else
            counts[(int) CFDegree.Success] = 20;

        var total = 0f;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0)
                continue;

            args.Degree = (CFDegree) i;
            var probability = counts[i] / 20f;
            Add(lists.Effects, probability);
            if (!rolls || attack == args.Degree.IsSuccess())
            {
                Add(lists.Landed, probability);
                if (TryComp(action, out CFHeightenComponent? heighten))
                {
                    foreach (var (rank, extra) in heighten.AtRank)
                    {
                        if (args.Rank >= rank)
                            Add(extra, probability);
                    }
                }
            }

            Add(args.Degree switch
            {
                CFDegree.CriticalSuccess => lists.CriticalSuccess,
                CFDegree.Success => lists.Success,
                CFDegree.Failure => lists.Failure,
                _ => lists.CriticalFailure,
            }, probability);
        }
        return total;

        void Add(List<CFEffect> effects, float probability)
        {
            foreach (var effect in effects)
                total += probability * EffectWorth(ent, effect, args, mode, target, foe, tactics, fighting);
        }
    }

    private float EffectWorth(
        Entity<CFGOAPComponent> ent,
        CFEffect effect,
        CFEffectArgs args,
        byte mode,
        EntityUid target,
        bool foe,
        CFGOAPTacticsPrototype tactics,
        bool fighting)
    {
        switch (effect)
        {
            case CFVitalEnergyEffect vital:
                return VitalWorth(ent, vital, args, mode, target, foe, tactics);

            case CFHealEffect heal:
            {
                if (foe || _conditions.ImmuneToHealing(target) || !TryComp(target, out CFCombatantComponent? patient))
                    return 0f;

                var dice = heal.Dice + heal.HeightenDice * args.HeightenSteps;
                var average = dice * (heal.Die + 1) / 2f + heal.Flat + heal.HeightenFlat * args.HeightenSteps
                              + (heal.AddAbilityModifier ? args.AbilityModifier : 0);
                return HealingWorth(patient, average, tactics);
            }

            case CFStabilizeEffect:
                return !foe && Dying(target) ? tactics.Rescue : 0f;

            case CFApplyConditionEffect condition:
                return ConditionWorth(condition, target, foe, tactics, mode, fighting);

            case CFDamageEffect damage:
            {
                if (!args.ModeFits(damage.OnlyModes)
                    || args.Traits.Contains("Nonlethal") && _conditions.ImmuneToNonlethal(target))
                    return 0f;

                var scale = damage.ScaleByDegree ? _effects.DamageMultiplier(args) : 1f;
                if (scale <= 0f)
                    return 0f;

                var level = CompOrNull<CFCombatantComponent>(ent)?.Level ?? 1;
                var extra = damage.DiceEveryLevels > 0 ? (level - 1) / damage.DiceEveryLevels : 0;
                var dice = damage.Dice + damage.HeightenDice * args.HeightenSteps;
                if (damage.DiceFromLevel)
                    dice = Math.Max(dice, level);

                var flat = damage.Flat + damage.HeightenFlat * args.HeightenSteps
                    + (damage.AddAbilityModifier ? args.AbilityModifier : 0)
                    + (damage.FlatEveryLevels > 0 ? (level - 1) / damage.FlatEveryLevels : 0);
                var type = args.DamageTypeOverride ?? damage.DamageType;
                var average = ((dice + extra) * (damage.Die + 1) / 2f + flat) * scale;
                var damageDone = AfterResistance(target, type.Id, average, true);

                var persistentFlat = damage.PersistentFlat + damage.HeightenPersistentFlat * args.HeightenSteps;
                if (damage.PersistentFlatPerLevel > 0)
                    persistentFlat += Math.Max(1, (int) (level * damage.PersistentFlatPerLevel));
                if (damage.PersistentDice > 0 || persistentFlat > 0)
                {
                    var persistentType = damage.PersistentType ?? type;
                    var tick = ((damage.PersistentDice + extra) * (damage.PersistentDie + 1) / 2f + persistentFlat)
                        * (scale >= 2 ? 2 : 1);
                    var current = _bonuses.PersistentAverage(target, persistentType);
                    damageDone += PersistentRounds * Math.Max(0f,
                        AfterResistance(target, persistentType.Id, tick, false)
                        - AfterResistance(target, persistentType.Id, current, false));
                }

                var value = tactics.Strike * damageDone / OwnDamage(ent);
                return foe ? value : -value;
            }

            case CFBonusEffect bonus:
            {
                // A blessing is for a fight, and only for someone who has no such help already.
                if (!fighting || bonus.Value <= 0 || _bonuses.Total(target, bonus.Stat) > 0)
                    return 0f;

                return foe ? -tactics.Buff : tactics.Buff;
            }

            default:
                return 0f;
        }
    }

    private float AfterResistance(EntityUid target, string type, float average, bool magical)
    {
        if (average <= 0f)
            return 0f;

        var rounded = (int) MathF.Ceiling(average);
        return Math.Max(0f, _bonuses.ModifyDamage(target, type, rounded, magical) - (rounded - average));
    }

    private float ConditionWorth(CFApplyConditionEffect effect, EntityUid target, bool foe,
        CFGOAPTacticsPrototype tactics, byte mode, bool fighting)
    {
        var kind = effect.Condition;
        if (!fighting || effect.OnlyMode != 0 && effect.OnlyMode != mode
            || effect.OnlyModes.Count > 0 && !effect.OnlyModes.Contains(mode)
            || _conditions.IsImmune(target, kind))
            return 0f;

        var state = CompOrNull<CFConditionComponent>(target);
        var present = kind switch
        {
            CFConditionKind.Prone => _conditions.IsProne(target),
            CFConditionKind.Asleep or CFConditionKind.Paralyzed => _conditions.Incapacitated(target)
                || state?.KnockedOutUntil > _timing.CurTime || _mobState.IsCritical(target),
            CFConditionKind.Concealed or CFConditionKind.Invisible => state?.Concealed == true,
            CFConditionKind.OffGuard => state?.OffGuardAll == true,
            CFConditionKind.SpellShield => state?.ShieldHardness > 0,
            CFConditionKind.Calmed => state?.Calmed == true,
            CFConditionKind.Frightened => _conditions.Frightened(target) >= effect.Value,
            CFConditionKind.Clumsy => _conditions.Clumsy(target) >= effect.Value,
            CFConditionKind.Stupefied => _conditions.Stupefied(target) >= effect.Value,
            _ => _conditions.Has(target, kind),
        };
        if (present)
            return 0f;

        var helpful = kind is CFConditionKind.Concealed or CFConditionKind.Invisible or CFConditionKind.Sanctuary
            or CFConditionKind.Darkvision or CFConditionKind.SpellShield or CFConditionKind.Quickened;
        if (helpful)
            return foe ? -tactics.Buff : tactics.Buff;

        var share = kind switch
        {
            CFConditionKind.Paralyzed or CFConditionKind.Petrified or CFConditionKind.Controlled => 2.5f,
            CFConditionKind.Asleep or CFConditionKind.Fleeing or CFConditionKind.Restrained
                or CFConditionKind.Blinded or CFConditionKind.Confused => 1.5f,
            CFConditionKind.Prone or CFConditionKind.Stunned or CFConditionKind.Slowed
                or CFConditionKind.Sickened => 1f,
            CFConditionKind.Dazzled or CFConditionKind.Deafened or CFConditionKind.Fascinated => 0.25f,
            _ => 0.6f,
        };
        return (foe ? 1f : -1f) * tactics.Strike * share;
    }

    private float VitalWorth(
        Entity<CFGOAPComponent> ent,
        CFVitalEnergyEffect vital,
        CFEffectArgs args,
        byte mode,
        EntityUid target,
        bool foe,
        CFGOAPTacticsPrototype tactics)
    {
        if (!TryComp(target, out CFCombatantComponent? combat))
            return 0f;

        var dice = vital.Dice + vital.HeightenDice * args.HeightenSteps;
        var flat = vital.HealingFlatMode == 0 || vital.HealingFlatMode == mode
            ? vital.HealingFlat + vital.HeightenHealingFlat * args.HeightenSteps
            : 0;
        var rolled = dice * (vital.Die + 1) / 2f;
        var average = rolled + flat;

        if (CFVitalEnergies.HealsFor(EntityManager, ent, target, vital.Energy))
        {
            if (_conditions.ImmuneToHealing(target))
                return 0f;

            if (foe)
                return -tactics.Heal * 0.5f;

            return HealingWorth(combat, average, tactics);
        }

        if (CFVitalEnergies.HarmsFor(EntityManager, ent, target, vital.Energy))
        {
            // The healing flat is healing only: harm is the dice.
            var energy = CFVitalEnergies.Harms(EntityManager, target, vital.Energy)
                ? vital.Energy : CFVitalEnergies.Other(vital.Energy);
            var amount = AfterResistance(target, energy.ToString(), rolled * _effects.DamageMultiplier(args), false);
            var value = tactics.Strike * amount / OwnDamage(ent);
            return foe ? value : -value;
        }

        return 0f;
    }

    private static float HealingWorth(CFCombatantComponent combat, float average, CFGOAPTacticsPrototype tactics)
    {
        if (combat.Dying > 0)
            return tactics.Rescue;

        var missing = combat.MaxHp - combat.CurrentHp;
        if (missing <= 0 || combat.MaxHp <= 0)
            return 0f;

        var need = NeedCurve.Evaluate(missing / (float) combat.MaxHp);
        return tactics.Heal * need * Math.Min(1f, missing / Math.Max(1f, average));
    }

    /// <summary>A spell that rolls an attack, which counts toward Multiple Attack Penalty.</summary>
    private bool IsSpellAttack(EntityUid spell)
    {
        return CompOrNull<CFCheckComponent>(spell)?.Defense == CFDefenseType.ArmorClass;
    }

    /// <summary>What one of its own Strikes deals on average, to weigh a spell's damage against.</summary>
    private float OwnDamage(Entity<CFGOAPComponent> ent)
    {
        return TryPreview(ent, out _, out var strike) && strike.AverageDamage > 0f ? strike.AverageDamage : ReferenceDamage;
    }
}
