using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Spells;
using Content.Shared.Mobs.Components;
using Content.Server.CF.GOAP.Steering;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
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

    /// <summary>How long a dim creature keeps the same wrong idea of a foe.</summary>
    private static readonly TimeSpan NoiseHold = TimeSpan.FromSeconds(4);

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
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFCoverSystem _cover = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    private readonly CFBufferPool<Entity<MobStateComponent>> _creatures = new();
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;

    /// <summary>How far it looks for a foe that has it in reach, in tiles.</summary>
    private const float StepSearchTiles = 3f;

    /// <summary>How far it looks for a tile with more cover, in tiles.</summary>
    private const int CoverSearchTiles = 3;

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
        if (tactics.Insight is { } insight)
            return insight;

        if (tier is not { InsightFromWisdom: true })
            return CFGOAPTacticsPrototype.DefaultInsight;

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

        // A dim creature's judgement wanders. Seeded through the game's random, so a test can pin it, and held a while
        // for each foe, or it would turn from one to the other and back on every think.
        if (tier is { Noise: > 0f })
            score *= 1f + Noise(ent, target, tier.Noise);

        return score;
    }

    /// <summary>The wander in its judgement of this foe, rolled again once <see cref="NoiseHold"/> has passed.</summary>
    private float Noise(Entity<CFGOAPComponent> ent, EntityUid target, float noise)
    {
        var now = _timing.CurTime;
        if (ent.Comp.Noise.TryGetValue(target, out var held) && now < held.Until)
            return held.Value;

        // Forget foes it has not judged for a while, so the list stays short.
        foreach (var (other, old) in ent.Comp.Noise)
        {
            if (now >= old.Until)
                ent.Comp.Noise.Remove(other);
        }

        var value = _random.NextFloat(-noise, noise);
        ent.Comp.Noise[target] = (value, now + NoiseHold);
        return value;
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
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(target), ClusterTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var other in near.List)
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

        // A creature that fights in turns does it all through its turn, never one Strike or Feint at a time.
        if (tactics.TurnChaining && action.ValuedBy is CFGOAPValue.Strike or CFGOAPValue.HoldBack or CFGOAPValue.Demoralize or CFGOAPValue.Feint or CFGOAPValue.Shoot)
            return 0f;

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
            case CFGOAPValue.Turn:
                return tactics.TurnChaining ? TurnValue(ent, action.AidOnly, !action.FromRange) : 0f;
            default:
                return 1f;
        }
    }

    /// <summary>The best turn it could make on a full pool, per action, so it weighs against a single Strike.</summary>
    private float TurnValue(Entity<CFGOAPComponent> ent, bool aidOnly = false, bool inReach = false)
    {
        var parts = new List<CFGOAPTurnOption>();
        if (!PlanTurn(ent, parts, out var score, aidOnly, inReach))
            return 0f;

        var actions = 0;
        foreach (var part in parts)
        {
            actions += CFGOAPTurnPlanner.CostOf(part);
        }

        return score / Math.Max(1, actions);
    }

    /// <summary>
    /// Plans the next turn for a full pool, from no Multiple Attack Penalty, as a burst begins: the parts go in
    /// <paramref name="parts"/>. False when nothing is worth doing. <paramref name="inReach"/> plans Strikes as if the
    /// target were in reach, for a turn whose plan gets it there. <paramref name="actions"/> and <paramref name="stage"/>
    /// plan the rest of a burst that has had actions taken from it.
    /// </summary>
    public bool PlanTurn(Entity<CFGOAPComponent> ent, List<CFGOAPTurnOption> parts, out float score, bool aidOnly = false, bool inReach = false,
        int? actions = null, int? stage = null)
    {
        var options = new List<CFGOAPTurnOption>();
        TurnOptions(ent, options, aidOnly, inReach);
        return CFGOAPTurnPlanner.TryPlan(actions ?? FullPool(ent), stage ?? 0, options, parts, out score);
    }

    /// <summary>How many actions a full pool holds.</summary>
    private int FullPool(EntityUid uid)
    {
        if (!TryComp(uid, out CFActionPoolComponent? pool))
            return 3;

        return pool.StaminaPerAction <= 0f
            ? pool.MaxActions
            : (int) MathF.Floor(CFActionPoolSystem.MaxStamina(pool) / pool.StaminaPerAction + 0.001f);
    }

    /// <summary>
    /// The parts it could make in a turn, each valued by the same odds as on its own: against its target, and the spells
    /// it could cast at anyone. <paramref name="aidOnly"/> keeps to spells for its friends, and
    /// <paramref name="inReach"/> offers a Strike before the target is in reach.
    /// </summary>
    public void TurnOptions(Entity<CFGOAPComponent> ent, List<CFGOAPTurnOption> options, bool aidOnly = false, bool inReach = false)
    {
        options.Clear();
        var tactics = TacticsOf(ent.Comp);
        var casts = new List<CFGOAPCastChoice>();
        CastChoices(ent, casts, aidOnly);
        var castRange = 0f;
        foreach (var cast in casts)
        {
            if (cast.Value <= 0f)
                continue;

            var worth = cast.Value * cast.Actions;
            var slot = TryComp(cast.Spell, out CFSpellComponent? spell) && (spell.Focus || spell.Rank > 0);
            var range = 0f;
            if (!aidOnly && !inReach && tactics.TurnCover > 0 && cast.Target is { } aim && Foe(ent, aim)
                && cast.Mode == 0 && !HasComp<CFAreaEffectComponent>(cast.Spell)
                && TryComp(cast.Spell, out CFTargetingComponent? targeting) && !targeting.Touch)
            {
                range = Math.Min(CastSearchTiles, targeting.RangeFeet / CFMelee.FeetPerTile);
                castRange = Math.Max(castRange, range);
            }
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Cast, worth, worth, worth, Attack: IsSpellAttack(cast.Spell), Once: true, Cost: cast.Actions, Cast: cast, Slot: slot,
                CastFromCover: range > 0));
        }

        if (aidOnly)
            return;

        foreach (var ability in tactics.TurnAbilities)
        {
            if (ability.Worth > 0f && TryAbility(ent, ability, out var used, out var cost))
                options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Ability, ability.Worth, ability.Worth, ability.Worth, Once: true, Cost: cost, Ability: used));
        }

        // A Strike is only offered with the target in reach, or for a turn whose plan closes to it first: a caster that
        // fights from afar does not plan to swing.
        inReach |= (ent.Comp.Facts & (ulong) CFGOAPFact.TargetInReach) != 0;
        if (inReach && TryPreview(ent, out _, out var strike) && _strikes.TryMeleeWeapon(ent, out var weapon, out _))
        {
            var dc = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, Insight(ent, tactics, Tier(ent)));
            float At(int stage)
            {
                var share = CFGOAPOdds.StrikeShare(strike.Attack, CFMelee.MapPenalty(stage, weapon.Agile), dc);
                return share < tactics.Discipline ? 0f : share * tactics.Strike;
            }

            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Strike, At(0), At(1), At(2), Attack: true));
        }

        // Out of a foe's reach before anything else, then to a tile with more cover to shoot from.
        // Only with a shot to take from out there: stepping away from a foe it means to stab, or with nothing to loose,
        // would waste the turn.
        if (tactics.TurnStep > 0f
            && (ent.Comp.Facts & (ulong) CFGOAPFact.HasShot) != 0
            && TryFoeInReach(ent, out _))
        {
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Step, tactics.TurnStep, tactics.TurnStep, tactics.TurnStep,
                Once: true, First: true, NeedsShotAfter: true));
        }

        var hasShot = (ent.Comp.Facts & (ulong) CFGOAPFact.HasShot) != 0;
        if (tactics.TurnCover > 0f
            && (hasShot || castRange > 0f)
            && ent.Comp.Target is { } shotAt
            && TryCoverSpot(ent, shotAt, out var spot, out var gain, hasShot ? float.MaxValue : castRange))
        {
            var feet = (_transform.GetWorldPosition(shotAt) - spot).Length() * CFMelee.FeetPerTile;
            for (var i = 0; i < options.Count; i++)
            {
                if (options[i].CastFromCover && options[i].Cast is { } cast
                    && Comp<CFTargetingComponent>(cast.Spell).RangeFeet < feet)
                    options[i] = options[i] with { CastFromCover = false };
            }
            var worth = tactics.TurnCover * gain;
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Stride, worth, worth, worth, Once: true, Cost: 0, NeedsShotAfter: true, Spot: spot));
        }

        // A shot, while it has a loaded bow and a line (the shot sensor's HasShot), valued as a Strike is.
        if ((ent.Comp.Facts & (ulong) CFGOAPFact.HasShot) != 0
            && ent.Comp.Target is { } aimed
            && !TerminatingOrDeleted(aimed)
            && _strikes.TryPreviewRanged(ent, aimed, out var shot))
        {
            var dc = CFGOAPOdds.JudgedDc(shot.Attack, shot.ArmorClass, Insight(ent, tactics, Tier(ent)));
            float ShotAt(int stage)
            {
                var share = CFGOAPOdds.StrikeShare(shot.Attack, CFMelee.MapPenalty(stage, false), dc);
                return share < tactics.Discipline ? 0f : share * tactics.Strike;
            }

            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Shoot, ShotAt(0), ShotAt(1), ShotAt(2), Attack: true));

            // The first shot ends any earlier Take Cover. Evaluate the shelter that will remain.
            if (tactics.TurnCover > 0f
                && _cover.WallsBetween(_transform.GetMapCoordinates(aimed), _transform.GetMapCoordinates(ent), ent, aimed) == CFCover.Standard)
            {
                var worth = tactics.TurnCover;
                options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.TakeCover, worth, worth, worth, Once: true, Last: true));
            }
        }

        var demoralize = DemoralizeValue(ent, tactics);
        if (demoralize > 0f)
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Demoralize, demoralize, demoralize, demoralize, Once: true));

        var feint = FeintValue(ent, tactics);
        if (feint > 0f)
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.Feint, feint, feint, feint, Once: true, NeedsStrikeAfter: true));

        if (tactics.TurnShield > 0f && _shields.TryGetUsableShield(ent, out var shield) && !shield.Comp.Raised)
            options.Add(new CFGOAPTurnOption(CFGOAPTurnPart.RaiseShield, tactics.TurnShield, tactics.TurnShield, tactics.TurnShield, Once: true, Last: true));
    }

    /// <summary>The nearest living creature it could be harmed by that has it in reach.</summary>
    public bool TryFoeInReach(EntityUid uid, out EntityUid foe)
    {
        foe = default;
        var here = _transform.GetWorldPosition(uid);
        var best = float.MaxValue;
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(uid), StepSearchTiles + 3f, near.List);
        foreach (var other in near.List)
        {
            if (other.Owner == uid || !_mobState.IsAlive(other) || !_factions.CanHarm(other.Owner, uid))
                continue;

            var there = _transform.GetWorldPosition(other);
            if (!EntityManager.System<CFSizeSystem>().InReach(other, uid))
                continue;

            var distance = (there - here).LengthSquared();
            if (distance < best)
            {
                best = distance;
                foe = other.Owner;
            }
        }

        return foe.IsValid();
    }

    /// <summary>
    /// The tile within <see cref="CoverSearchTiles"/> where it would have the most more cover from its target than it
    /// has now, walls only, with a clear centre line to shoot along and out of the target's reach. The gain is a share
    /// of greater cover from none.
    /// </summary>
    public bool TryCoverSpot(EntityUid uid, EntityUid target, out System.Numerics.Vector2 spot, out float gain,
        float maxRange = float.MaxValue)
    {
        spot = default;
        gain = 0f;
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var from = _transform.GetMapCoordinates(target);
        var here = _transform.GetMapCoordinates(uid);
        var now = CoverShare(_cover.WallsBetween(from, here, uid, target));
        var centre = _maps.TileIndicesFor(gridUid, grid, here);
        var bestDistance = float.MaxValue;
        for (var dx = -CoverSearchTiles; dx <= CoverSearchTiles; dx++)
        {
            for (var dy = -CoverSearchTiles; dy <= CoverSearchTiles; dy++)
            {
                if (dx * dx + dy * dy > CoverSearchTiles * CoverSearchTiles)
                    continue;

                var tile = centre + new Vector2i(dx, dy);
                var place = _transform.ToMapCoordinates(_maps.GridTileToLocal(gridUid, grid, tile));
                var more = CoverShare(_cover.WallsBetween(from, place, uid, target)) - now;
                if (more <= 0f
                    || more < gain
                    || (place.Position - from.Position).Length() > maxRange
                    || CFFlanking.InReach(from.Position, place.Position, CFFlanking.DefaultReachFeet)
                    || !_cover.ClearLine(from, place, uid, target)
                    || !_steering.IsWalkable(uid, place))
                    continue;

                var distance = (place.Position - here.Position).LengthSquared();
                if (more > gain || distance < bestDistance)
                {
                    gain = more;
                    bestDistance = distance;
                    spot = place.Position;
                }
            }
        }

        return gain > 0f;
    }

    private static float CoverShare(CFCover cover)
    {
        return cover switch
        {
            CFCover.Lesser => 0.33f,
            CFCover.Standard => 0.66f,
            CFCover.Greater => 1f,
            _ => 0f,
        };
    }

    /// <summary>
    /// The creature's own action for a turn ability, when it is off cooldown and enough living foes stand within reach
    /// of it. Its cost is what the action costs.
    /// </summary>
    private bool TryAbility(EntityUid uid, CFGOAPTurnAbility ability, out EntityUid used, out int cost)
    {
        used = default;
        cost = 0;
        foreach (var action in _actionSystem.GetActions(uid))
        {
            if (MetaData(action).EntityPrototype?.ID != ability.Action.Id || _actionSystem.IsCooldownActive(action.Comp))
                continue;

            used = action;
            cost = Math.Max(1, _pool.ActionCount(action));
            break;
        }

        if (!used.IsValid())
            return false;

        if (HasComp<CFGoblinWarSongComponent>(used))
            return WarSongTarget(uid, used) != null;

        var foes = 0;
        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(uid), ability.WithinTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var other in near.List)
        {
            if (other.Owner != uid && _mobState.IsAlive(other) && _factions.CanHarm(uid, other.Owner))
                foes++;
        }

        return foes >= Math.Max(1, ability.MinFoes);
    }

    public EntityUid? WarSongTarget(EntityUid uid, EntityUid action)
    {
        if (!TryComp(uid, out CFGOAPComponent? brain) || brain.Target is not { } target
            || (brain.Facts & (ulong) CFGOAPFact.TargetVisible) == 0
            || TerminatingOrDeleted(target) || !_mobState.IsAlive(target) || !_factions.CanHarm(uid, target)
            || _bonuses.Total(target, CFBonusStat.Will) < 0
            || !EntityManager.System<CFMonsterPerformanceSystem>().CanSingTo(action, uid, target))
            return null;

        return target;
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

        var dc = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, Insight(ent, tactics, Tier(ent)));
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
        var frightened = CFGOAPOdds.HitValue(skill, CFGOAPOdds.JudgedDc(skill, realDc, Insight(ent, tactics, Tier(ent))));
        var ac = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, Insight(ent, tactics, Tier(ent)));
        return frightened * CFGOAPOdds.BonusShare(strike.Attack, 1, ac) * FrightenedStrikes * tactics.Frighten;
    }

    private float FeintValue(Entity<CFGOAPComponent> ent, CFGOAPTacticsPrototype tactics)
    {
        if (tactics.Feint <= 0f
            || !TryPreview(ent, out var target, out var strike)
            || !_maneuvers.CanUse(ent, CFBasicAction.Feint, target)
            || !_conditions.TryGetFeintCheck(ent, target, out var skill, out var realDc))
            return 0f;

        var chance = CFGOAPOdds.Chance(skill, CFGOAPOdds.JudgedDc(skill, realDc, Insight(ent, tactics, Tier(ent))));
        var ac = CFGOAPOdds.JudgedDc(strike.Attack, strike.ArmorClass, Insight(ent, tactics, Tier(ent)));
        return chance * CFGOAPOdds.BonusShare(strike.Attack, OffGuardBonus, ac) * tactics.Feint;
    }
}
