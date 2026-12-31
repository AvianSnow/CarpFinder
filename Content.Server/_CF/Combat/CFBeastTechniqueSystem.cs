using System.Numerics;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Terrain;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

/// <summary>A charge uses ordinary movement and collision. The next swing pays the Strike part of the cost.</summary>
[RegisterComponent]
public sealed partial class CFBeastAdvanceComponent : Component
{
    public MapCoordinates Start;
    public Vector2 Previous;
    public float Travelled;
    public float Limit;
    public TimeSpan Expires;
    public EntityUid? Screech;
    public readonly HashSet<EntityUid> Heard = new();
}

public sealed partial class CFBeastTechniqueSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedActionsSystem _actionSystem = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFMonsterAttackSystem _attacks = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;

    private const string RushSource = "beast-rush";
    private const string ChargeSource = "beast-charge";
    private TimeSpan _nextThink;

    private static string Label(CFBeastTechnique technique) => technique switch
    {
        CFBeastTechnique.Rush => "cf-beast-rush",
        CFBeastTechnique.BoarCharge => "cf-beast-boar-charge",
        CFBeastTechnique.LurchingCharge => "cf-beast-lurching-charge",
        CFBeastTechnique.LeapingCharge => "cf-beast-leaping-charge",
        CFBeastTechnique.ScreechingAdvance => "cf-beast-screeching-advance",
        CFBeastTechnique.Coil => "cf-beast-coil",
        CFBeastTechnique.Worry => "cf-beast-worry",
        _ => "cf-beast-frenzy",
    };

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFBeastTechniqueComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer(ent.Comp.Technique switch
        {
            CFBeastTechnique.Rush => "CFActMonsterRush",
            CFBeastTechnique.BoarCharge => "CFActMonsterBoarCharge",
            CFBeastTechnique.LurchingCharge => "CFActMonsterLurchingCharge",
            CFBeastTechnique.LeapingCharge => "CFActMonsterLeapingCharge",
            CFBeastTechnique.ScreechingAdvance => "CFActMonsterScreechingAdvance",
            CFBeastTechnique.Coil => "CFActMonsterCoil",
            CFBeastTechnique.Worry => "CFActMonsterWorry",
            _ => "CFActMonsterFrenzy",
        }));

        if (ent.Comp.Technique is CFBeastTechnique.Worry or CFBeastTechnique.Rush or CFBeastTechnique.LurchingCharge
            or CFBeastTechnique.ScreechingAdvance)
            args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterGrabOnHit"));
    }

    [SubscribeLocalEvent]
    private void OnButtonState(Entity<CFBeastTechniqueComponent> ent, ref CFMonsterButtonStateEvent args)
    {
        if (args.Button == CFMonsterButton.GrabOnHit)
            args.Toggled = ent.Comp.GrabOnHit;
        else if (args.Button == CFMonsterButton.Technique)
        {
            var busy = ent.Comp.Coiled || HasComp<CFBeastAdvanceComponent>(ent);
            args.Toggled = busy || ent.Comp.Prepared;
            args.Enabled = !busy;
        }
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFBeastTechniqueComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (args.Button == CFMonsterButton.GrabOnHit)
        {
            ent.Comp.GrabOnHit = !ent.Comp.GrabOnHit;
            args.Done = true;
        }
        else if (args.Button == CFMonsterButton.Technique)
            args.Done = Prepare(ent);
    }

    private bool Ready(EntityUid uid)
    {
        return _mobs.IsAlive(uid) && !_conditions.Incapacitated(uid) && !_conditions.CannotActHostile(uid)
            && !_conditions.Has(uid, CFConditionKind.Asleep) && !_conditions.Has(uid, CFConditionKind.Paralyzed);
    }

    public bool Prepare(EntityUid uid)
    {
        if (!TryComp(uid, out CFBeastTechniqueComponent? technique) || !Ready(uid)
            || !TryComp(uid, out CFCombatantComponent? combat) || HasComp<CFBeastAdvanceComponent>(uid))
            return false;

        var kind = technique.Technique;
        if (kind == CFBeastTechnique.Coil)
        {
            if (technique.Coiled || !_pool.TrySpendActions(uid, 1))
                return false;
            Coil(uid, technique, combat, true);
        }
        else if (kind is CFBeastTechnique.Worry or CFBeastTechnique.DraconicFrenzy)
        {
            technique.Prepared = !technique.Prepared;
            return true;
        }
        else
        {
            if (_conditions.IsProne(uid) || _conditions.Has(uid, CFConditionKind.Immobilized)
                || _conditions.Has(uid, CFConditionKind.Restrained))
                return false;

            var leap = kind == CFBeastTechnique.LeapingCharge;
            if (!_pool.CanAffordActions(uid, leap ? 1 : 2))
                return false;

            EntityUid? screech = null;
            if (kind == CFBeastTechnique.ScreechingAdvance)
            {
                foreach (var action in _actionSystem.GetActions(uid))
                {
                    if (MetaData(action).EntityPrototype?.ID != "CFActOwlbearScreech" || _actionSystem.IsCooldownActive(action.Comp))
                        continue;

                    var ev = new CFActivityInstantEvent();
                    _actionSystem.PerformAction(uid, action, ev);
                    if (ev.Handled)
                        screech = action.Owner;
                    break;
                }
                if (screech == null)
                    return false;
            }

            // A Leaping Charge is paid by the talon swing alone.
            if (!leap && !_pool.TrySpendActions(uid, 1))
                return false;

            var advance = EnsureComp<CFBeastAdvanceComponent>(uid);
            advance.Start = _transform.GetMapCoordinates(uid);
            advance.Previous = advance.Start.Position;
            advance.Travelled = 0;
            advance.Screech = screech;
            advance.Heard.Clear();
            advance.Limit = kind switch
            {
                CFBeastTechnique.Rush => (combat.SpeedFeet + 10) / CFMelee.FeetPerTile,
                CFBeastTechnique.LeapingCharge => 2f,
                _ => 2 * combat.SpeedFeet / CFMelee.FeetPerTile,
            };
            advance.Expires = _timing.CurTime + TimeSpan.FromSeconds(leap ? 1 : 6);
            if (kind == CFBeastTechnique.Rush)
                _bonuses.AddBonus(uid, CFBonusStat.Speed, CFBonusType.Circumstance, 10, 6f, source: RushSource);
            if (leap)
                _terrain.IgnoreAllFor(uid, 1f);
            if (screech != null)
                Hear(uid, advance, first: true);
        }

        _popup.PopupEntity(Loc.GetString(Label(kind)), uid);
        return true;
    }

    private void Coil(EntityUid uid, CFBeastTechniqueComponent technique, CFCombatantComponent combat, bool coiled)
    {
        technique.Coiled = coiled;
        combat.NaturalReachFeet = coiled ? 10 : 5;
        Dirty(uid, combat);
        var options = EnsureComp<CFCombatOptionsComponent>(uid);
        options.ReactiveStrike = coiled;
        Dirty(uid, options);
        EntityManager.System<CFFlankingSystem>().RefreshReach(uid);
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFBeastTechniqueComponent> ent, ref CFStrikeResolvedEvent args)
    {
        if (ent.Comp.Coiled && args.User == ent.Owner && args.Melee && TryComp(ent, out CFCombatantComponent? combat))
            Coil(ent, ent.Comp, combat, false);
    }

    private void Hear(EntityUid uid, CFBeastAdvanceComponent advance, bool first)
    {
        if (advance.Screech is not { } action || TerminatingOrDeleted(action))
            return;

        var here = _transform.GetMapCoordinates(uid);
        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(here, 16f))
        {
            if (other == uid || advance.Heard.Contains(other) || !_mobs.IsAlive(other)
                || Vector2.Distance(here.Position, _transform.GetWorldPosition(other)) > 16f
                || !_effects.CanReachCreature(uid, here, other))
                continue;

            advance.Heard.Add(other);
            // The granted screech already rolled for those in its first emanation.
            if (!first)
                _effects.ResolveTarget(action, uid, other, here);
        }
    }

    private bool UpdateDistance(EntityUid uid, CFBeastAdvanceComponent advance)
    {
        var here = _transform.GetMapCoordinates(uid);
        advance.Travelled += Vector2.Distance(here.Position, advance.Previous);
        advance.Previous = here.Position;
        return here.MapId == advance.Start.MapId && advance.Travelled <= advance.Limit + 0.01f
            && advance.Expires > _timing.CurTime && Ready(uid)
            && !_conditions.Has(uid, CFConditionKind.Immobilized) && !_conditions.IsProne(uid)
            && !(CompOrNull<CFConditionComponent>(uid)?.ForcedMovementUntil > _timing.CurTime);
    }

    private void FinishAdvance(EntityUid uid)
    {
        // Deferred removal still leaves the advance visible to another swing on the same tick.
        Comp<CFBeastAdvanceComponent>(uid).Expires = TimeSpan.Zero;
        _bonuses.RemoveBonusesFrom(uid, RushSource);
        RemCompDeferred<CFBeastAdvanceComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var active = EntityQueryEnumerator<CFBeastAdvanceComponent>();
        while (active.MoveNext(out var uid, out var advance))
        {
            if (!UpdateDistance(uid, advance))
                FinishAdvance(uid);
            else if (advance.Screech != null)
                Hear(uid, advance, first: false);
        }

        if (_timing.CurTime < _nextThink)
            return;

        _nextThink = _timing.CurTime + TimeSpan.FromSeconds(0.1);
        var enabled = _config.GetCVar(CCVars.NPCEnabled);
        var query = EntityQueryEnumerator<CFBeastTechniqueComponent>();
        while (query.MoveNext(out var uid, out var technique))
        {
            if ((!enabled && !HasComp<ActorComponent>(uid)) || !Ready(uid))
                continue;

            if (technique.Technique == CFBeastTechnique.DraconicFrenzy)
            {
                if (technique.TwistingTail)
                    CheckTail(uid);
                continue;
            }

            if (technique.Technique == CFBeastTechnique.Worry || technique.Coiled || HasComp<CFBeastAdvanceComponent>(uid)
                || HasComp<ActorComponent>(uid) || !TryComp(uid, out CFGOAPComponent? brain) || brain.Paused
                || !CFGOAPSystem.Knows(brain, CFGOAPFact.TargetVisible) || brain.Target is not { } target
                || TerminatingOrDeleted(target) || !_mobs.IsAlive(target) || !_factions.CanHarm(uid, target))
                continue;

            var distance = Vector2.Distance(_transform.GetWorldPosition(uid), _transform.GetWorldPosition(target));
            if (technique.Technique == CFBeastTechnique.Coil)
            {
                if (distance > _sizes.ReachTo(uid, target) && distance <= 4f)
                    Prepare(uid);
                continue;
            }

            if (!TryComp(uid, out CFGOAPSteeringComponent? steering) || !steering.Moving
                || !TryComp(uid, out CFCombatantComponent? combat) || _sizes.InReach(uid, target))
                continue;

            var limit = technique.Technique switch
            {
                CFBeastTechnique.LeapingCharge => 2f,
                CFBeastTechnique.Rush => (combat.SpeedFeet + 10) / CFMelee.FeetPerTile,
                _ => 2 * combat.SpeedFeet / CFMelee.FeetPerTile,
            };
            if (distance <= limit + _sizes.ReachTo(uid, target))
                Prepare(uid);
        }
    }

    [SubscribeLocalEvent]
    private void OnSwing(Entity<CFBeastTechniqueComponent> ent, ref CFBeastSwingEvent args)
    {
        foreach (var target in args.Targets)
        {
            if (!Legal(ent, target, ent.Comp.Technique == CFBeastTechnique.Worry ? 10 : 5))
                continue;
            args.Handled = FinishSwing(ent, target);
            return;
        }
    }

    private bool Legal(EntityUid uid, EntityUid target, int feet)
    {
        return uid != target && _mobs.IsAlive(target) && HasComp<CFCombatantComponent>(target)
            && _factions.CanHarm(uid, target) && _sizes.InReach(uid, target, feet)
            && _stealth.Detection(target, uid) == CFDetection.Observed
            && _interaction.InRangeUnobstructed(uid, target, 4f);
    }

    /// <summary>The initiating swing already cost one action. Worry replaces the swing, Frenzy adds one action.</summary>
    public bool FinishSwing(EntityUid uid, EntityUid target)
    {
        if (!TryComp(uid, out CFBeastTechniqueComponent? technique) || !Ready(uid)
            || !Legal(uid, target, technique.Technique == CFBeastTechnique.Worry ? 10 : 5))
            return false;

        var kind = technique.Technique;
        if (kind is CFBeastTechnique.Worry or CFBeastTechnique.DraconicFrenzy)
        {
            if (HasComp<ActorComponent>(uid) && !technique.Prepared)
                return false;

            technique.Prepared = false;
            if (kind == CFBeastTechnique.Worry)
                return Worry(uid, target);

            return Frenzy(uid, target);
        }

        if (!TryComp(uid, out CFBeastAdvanceComponent? advance))
            return false;

        var valid = UpdateDistance(uid, advance);
        FinishAdvance(uid);
        if (!valid || advance.Travelled < 0.1f || kind is CFBeastTechnique.Rush or CFBeastTechnique.ScreechingAdvance)
            return false;

        var bonus = kind switch
        {
            CFBeastTechnique.LeapingCharge => 1,
            CFBeastTechnique.BoarCharge when advance.Travelled >= 4f => 2,
            CFBeastTechnique.LurchingCharge when Vector2.Distance(advance.Start.Position, advance.Previous) >= 4f => 2,
            _ => 0,
        };

        if (bonus == 0)
            return false;

        _bonuses.AddBonus(uid, CFBonusStat.AttackRoll, CFBonusType.Circumstance, bonus, 1f, source: ChargeSource, label: Loc.GetString("cf-factor-charge"));
        try
        {
            if (kind == CFBeastTechnique.LeapingCharge)
                StrikeWith(uid, target, "talon");
            else
                _strikes.PerformStrike(uid, target, _strikes.UnarmedStats(uid), uid, melee: true);
        }
        finally
        {
            _bonuses.RemoveBonusesFrom(uid, ChargeSource);
        }
        return true;
    }

    private bool Worry(EntityUid uid, EntityUid target)
    {
        if (!TryComp(target, out CFConditionComponent? held) || !held.Grabbed || held.Grabber != uid)
            return false;

        _pool.CountAttack(uid);
        var degree = _conditions.RollDefense(target, CFDefenseType.Fortitude, 20, out _, source: uid);
        var damage = _effects.Roll(1, 10, 2);
        damage = degree switch
        {
            CFDegree.CriticalSuccess => 0,
            CFDegree.Success => damage / 2,
            CFDegree.CriticalFailure => damage * 2,
            _ => damage,
        };
        if (damage > 0)
            _effects.DealDamage(uid, target, damage, "Piercing", critical: degree == CFDegree.CriticalFailure);
        _popup.PopupEntity(Loc.GetString("cf-beast-worry"), uid);
        return true;
    }

    private bool Frenzy(EntityUid uid, EntityUid target)
    {
        if (!Legal(uid, target, 5) || !_pool.TrySpendActions(uid, 1))
            return false;

        _popup.PopupEntity(Loc.GetString("cf-beast-frenzy"), uid);
        StrikeWith(uid, target, "claw");
        if (Legal(uid, target, 5))
            StrikeWith(uid, target, "claw");
        if (Legal(uid, target, 10))
            StrikeWith(uid, target, "tail");
        return true;
    }

    private bool StrikeWith(EntityUid uid, EntityUid target, string name, bool reaction = false)
    {
        if (!TryComp(uid, out CFMonsterAttacksComponent? attacks))
            return false;

        var index = attacks.Attacks.FindIndex(attack => attack.Name == name);
        if (index < 0)
            return false;

        var original = attacks.Current;
        _attacks.Select((uid, attacks), index);
        var hit = _strikes.PerformStrike(uid, target, _strikes.UnarmedStats(uid), uid, melee: true,
            attackPenalty: reaction ? -2 : 0, countMap: !reaction, fixedMap: reaction ? 0 : null);
        if (HasComp<ActorComponent>(uid))
            _attacks.Select((uid, attacks), original);
        return hit;
    }

    private void CheckTail(EntityUid dragon)
    {
        if (!TryComp(dragon, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted))
            return;

        foreach (var (uid, input) in _lookup.GetEntitiesInRange<InputMoverComponent>(Transform(dragon).Coordinates, 3f))
        {
            if ((!input.HasDirectionalMovement && CompOrNull<CFGOAPSteeringComponent>(uid)?.Moving != true)
                || !TryComp(uid, out PhysicsComponent? body) || body.LinearVelocity.LengthSquared() < 0.001f)
                continue;
            if (TryTail(dragon, uid))
                return;
        }
    }

    public bool TryTail(EntityUid dragon, EntityUid mover)
    {
        if (CompOrNull<CFBeastTechniqueComponent>(dragon) is not { Technique: CFBeastTechnique.DraconicFrenzy, TwistingTail: true }
            || !Ready(dragon) || !Legal(dragon, mover, 10) || _conditions.IsConfused(dragon)
            || CompOrNull<CFActionPoolComponent>(mover)?.StepCoveredUntil > _timing.CurTime
            || CompOrNull<CFConditionComponent>(mover)?.ForcedMovementUntil > _timing.CurTime
            || _conditions.Has(mover, CFConditionKind.Immobilized)
            || !TryComp(dragon, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted))
            return false;

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(dragon, options);
        _popup.PopupEntity(Loc.GetString("cf-beast-tail"), dragon);
        if (StrikeWith(dragon, mover, "tail", reaction: true) && _mobs.IsAlive(mover))
        {
            _physics.SetLinearVelocity(mover, Vector2.Zero);
            _conditions.ApplyImmobilized(mover, 0.5f);
        }
        return true;
    }
}
