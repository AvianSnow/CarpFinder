using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Factions;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Spells;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Tactics;

/// <summary>
/// Puts numbers on a fight. It rates targets for the sight sensor, and rates actions for the planner, all from what the
/// real rolls would use, so PF2e's math decides. Multiple Attack Penalty does most of the work: a third swing is
/// usually worth less than doing something else with the action.
/// </summary>
public sealed partial class CFGOAPTacticsSystem : EntitySystem
{
    /// <summary>A creature whose intelligence takes insight from Wisdom reads armor from this Wisdom modifier up.</summary>
    private const int WisdomToReadArmor = 3;

    /// <summary>Below this insight a creature cannot read a target's armor, and takes it to be average.</summary>
    private const float InsightToReadArmor = 0.5f;

    /// <summary>At this many tiles or more a target counts as far off.</summary>
    private const float ProximityTiles = 12f;

    /// <summary>How far round a target other enemies count toward a cluster, and how many make a full one.</summary>
    private const float ClusterTiles = 2f;

    private const float ClusterFull = 4f;

    /// <summary>A foe this close to a companion's master threatens them.</summary>
    private const float ThreatensMasterTiles = 2f;

    /// <summary>How many Strikes being frightened lasts for, roughly.</summary>
    private const int FrightenedStrikes = 2;

    /// <summary>What off-guard takes from AC, for the Strike after a Feint.</summary>
    private const int OffGuardBonus = 2;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFGOAPSystem _goap = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFCoverSystem _cover = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private CFGOAPTacticsPrototype TacticsOf(CFGOAPComponent goap)
    {
        return _prototypes.Index(goap.DirectiveTactics ?? goap.Tactics);
    }

    /// <summary>The tier of its intelligence its Intelligence modifier reaches, or null for a creature without one.</summary>
    public CFGOAPWitTier? Tier(Entity<CFGOAPComponent> ent)
    {
        if (ent.Comp.Intelligence is not { } id || !_prototypes.TryIndex(id, out var intelligence))
            return null;

        return intelligence.For(CompOrNull<CFAbilityScoreComponent>(ent)?.GetModifier(CFAbility.Intelligence) ?? 0);
    }

    /// <summary>How well it sizes a target up: its tactics' insight, or its Wisdom when its intelligence says so.</summary>
    private float Insight(Entity<CFGOAPComponent> ent, CFGOAPTacticsPrototype tactics, CFGOAPWitTier? tier)
    {
        if (tier is not { InsightFromWisdom: true })
            return tactics.Insight;

        var wisdom = CompOrNull<CFAbilityScoreComponent>(ent)?.GetModifier(CFAbility.Wisdom) ?? 0;
        return wisdom >= WisdomToReadArmor ? 1f : 0f;
    }

    /// <summary>How much this creature wants to fight that one. Only the order means anything.</summary>
    public float ScoreTarget(Entity<CFGOAPComponent> ent, EntityUid target, float tiles)
    {
        var tactics = TacticsOf(ent.Comp);
        var tier = Tier(ent);
        var insight = Insight(ent, tactics, tier);
        var weighsCasters = tier == null || tier.WeighsCasters;
        var hitValue = 0f;
        var couldDrop = false;
        if (_strikes.TryPreviewMelee(ent, target, out var strike))
        {
            hitValue = CFGOAPOdds.HitValue(strike.Attack, CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, insight));
            couldDrop = TryComp(target, out CFCombatantComponent? combat) && combat.CurrentHp <= strike.AverageDamage;
        }

        var score = CFGOAPTargetScore.Score(tactics, new CFGOAPTargetView(
            tiles,
            _goap.Health(target),
            hitValue,
            couldDrop,
            ent.Comp.Target == target,
            ent.Comp.HurtBy == target && _timing.CurTime < ent.Comp.HurtByUntil,
            weighsCasters && IsCaster(target),
            HasComp<CFCompanionComponent>(target),
            Inputs(ent, tactics, target, tiles, insight, weighsCasters)));

        // A dim creature's judgement wanders. Seeded through the game's random, so a test can pin it.
        if (tier is { Noise: > 0f })
            score *= 1f + _random.NextFloat(-tier.Noise, tier.Noise);

        return score;
    }

    /// <summary>A spellcaster: it has a spellbook, or keeps a spell going.</summary>
    private bool IsCaster(EntityUid target)
    {
        return HasComp<CFSpellbookComponent>(target)
               || TryComp(target, out CFSustainedCastsComponent? casts) && casts.Casts.Count > 0;
    }

    /// <summary>What its considerations read about the target. Only the inputs its tactics use are worked out.</summary>
    private Dictionary<CFGOAPInput, float>? Inputs(
        Entity<CFGOAPComponent> ent,
        CFGOAPTacticsPrototype tactics,
        EntityUid target,
        float tiles,
        float insight,
        bool weighsCasters)
    {
        if (tactics.Considerations.Count == 0)
            return null;

        var inputs = new Dictionary<CFGOAPInput, float>();
        foreach (var consideration in tactics.Considerations)
        {
            if (!inputs.ContainsKey(consideration.Input))
                inputs[consideration.Input] = Input(ent, target, tiles, consideration.Input, insight, weighsCasters);
        }

        return inputs;
    }

    private float Input(Entity<CFGOAPComponent> ent, EntityUid target, float tiles, CFGOAPInput input, float insight, bool weighsCasters)
    {
        switch (input)
        {
            case CFGOAPInput.MissingHp:
                return 1f - _goap.Health(target);
            case CFGOAPInput.LowAc:
                if (insight < InsightToReadArmor || !TryComp(target, out CFCombatantComponent? combat))
                    return 0.5f;

                return 1f - Math.Clamp((combat.ArmorClass - 10f) / 20f, 0f, 1f);
            case CFGOAPInput.Proximity:
                return 1f - Math.Clamp(tiles / ProximityTiles, 0f, 1f);
            case CFGOAPInput.IsCaster:
                return weighsCasters && IsCaster(target) ? 1f : 0f;
            case CFGOAPInput.Cover:
                return _cover.Cover(ent, target) switch
                {
                    CFCover.Lesser => 0.33f,
                    CFCover.Standard => 0.66f,
                    CFCover.Greater => 1f,
                    _ => 0f,
                };
            case CFGOAPInput.ClusterDensity:
                return Math.Clamp(EnemiesBeside(ent, target) / ClusterFull, 0f, 1f);
            case CFGOAPInput.ThreatensMaster:
                return TryComp(ent, out CFCompanionComponent? companion)
                       && companion.Summoner.IsValid()
                       && _factions.CanHarm(ent, target)
                       && _transform.InRange(target, companion.Summoner, ThreatensMasterTiles)
                    ? 1f
                    : 0f;
            default:
                return 0f;
        }
    }

    /// <summary>Other creatures it could harm within 2 tiles of the target: who an area there would catch too.</summary>
    private int EnemiesBeside(EntityUid uid, EntityUid target)
    {
        var count = 0;
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(_transform.GetMapCoordinates(target), ClusterTiles))
        {
            if (other.Owner != target && other.Owner != uid && _factions.CanHarm(uid, other.Owner))
                count++;
        }

        return count;
    }

    /// <summary>
    /// What an action is worth right now, where a clean Strike is 1. Zero rules it out. Its cost in the plan is divided
    /// by this, so what the fight makes worthless gets dear.
    /// </summary>
    public float Value(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        var tactics = TacticsOf(ent.Comp);
        switch (action.ValuedBy)
        {
            case CFGOAPValue.Strike:
                return StrikeValue(ent, tactics);
            case CFGOAPValue.Demoralize:
                return DemoralizeValue(ent, tactics);
            case CFGOAPValue.Feint:
                return FeintValue(ent, tactics);
            case CFGOAPValue.HoldBack:
                return tactics.Discipline > 0f ? 1f : 0f;
            default:
                return 1f;
        }
    }

    private bool TryPreview(Entity<CFGOAPComponent> ent, out EntityUid target, out CFStrikePreview strike)
    {
        strike = default;
        target = ent.Comp.Target ?? default;
        return target.IsValid() && !TerminatingOrDeleted(target) && _strikes.TryPreviewMelee(ent, target, out strike);
    }

    private float StrikeValue(Entity<CFGOAPComponent> ent, CFGOAPTacticsPrototype tactics)
    {
        // Something with no stats of its own to weigh, such as a stock mob.
        if (!TryPreview(ent, out _, out var strike))
            return tactics.Strike;

        var dc = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, tactics.Insight);
        var share = CFGOAPOdds.StrikeShare(strike.Attack, strike.Map, dc);
        return share < tactics.Discipline ? 0f : share * tactics.Strike;
    }

    private float DemoralizeValue(Entity<CFGOAPComponent> ent, CFGOAPTacticsPrototype tactics)
    {
        if (tactics.Frighten <= 0f
            || !TryPreview(ent, out var target, out var strike)
            || !_maneuvers.CanUse(ent, CFBasicAction.Demoralize, target)
            || !_conditions.TryGetDemoralizeCheck(ent, target, out var skill, out var realDc))
            return 0f;

        // A success is frightened 1 and a critical success is frightened 2, which is just what hit value counts.
        var frightened = CFGOAPOdds.HitValue(skill, CFGOAPOdds.JudgedDc(skill, realDc, tactics.Insight));
        var ac = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, tactics.Insight);
        return frightened * CFGOAPOdds.BonusShare(strike.Attack, 1, ac) * FrightenedStrikes * tactics.Frighten;
    }

    private float FeintValue(Entity<CFGOAPComponent> ent, CFGOAPTacticsPrototype tactics)
    {
        if (tactics.Feint <= 0f
            || !TryPreview(ent, out var target, out var strike)
            || !_maneuvers.CanUse(ent, CFBasicAction.Feint, target)
            || !_conditions.TryGetFeintCheck(ent, target, out var skill, out var realDc))
            return 0f;

        var chance = CFGOAPOdds.Chance(skill, CFGOAPOdds.JudgedDc(skill, realDc, tactics.Insight));
        var ac = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, tactics.Insight);
        return chance * CFGOAPOdds.BonusShare(strike.Attack, OffGuardBonus, ac) * tactics.Feint;
    }
}
