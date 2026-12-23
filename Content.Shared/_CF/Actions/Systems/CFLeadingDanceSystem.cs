using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Buckle.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Actions;

/// <summary>Leading Dance rolls once. Choosing the direction afterwards is optional and costs nothing.</summary>
public sealed partial class CFLeadingDanceSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private bool CanDance(EntityUid user, EntityUid target, EntityUid source)
    {
        return user != target && !TerminatingOrDeleted(target)
            && CompOrNull<ActionComponent>(source) is { Enabled: true } action && action.AttachedEntity == user
            && TryComp(user, out CFCombatantComponent? combat) && HasComp<CFAbilityScoreComponent>(user)
            && CFDefense.SkillRank(_prototypes, combat, "Performance") >= CFProficiencyRank.Trained
            && HasComp<CFActionPoolComponent>(user) && _pool.CanAffordActions(user, 1)
            && HasComp<CFCombatantComponent>(target) && _mobs.IsAlive(user) && _mobs.IsAlive(target)
            && _factions.CanHarm(user, target) && !_conditions.IsCharmedAgainst(user, target)
            && !_conditions.CannotActHostile(user) && !_conditions.Incapacitated(user)
            && !_conditions.IsConfused(user) && !_conditions.IsProne(user)
            && !_conditions.Has(user, CFConditionKind.Immobilized)
            && CompOrNull<CFConditionComponent>(user)?.Grabbed != true
            && CompOrNull<BuckleComponent>(user)?.Buckled != true
            && TryComp(user, out PhysicsComponent? body) && body.BodyType != BodyType.Static
            && _blocker.CanMove(user)
            && _interaction.InRangeUnobstructed(user, target, CFEffectSystem.AdjacentFeet / CFAreaGrid.FeetPerTile);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFLeadingDanceComponent> ent, ref ActionAttemptEvent args)
    {
        if (_net.IsServer && args.Target is { } target && !CanDance(args.User, target, ent.Owner))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-leading-dance-invalid");
        }
    }

    [SubscribeLocalEvent]
    private void OnDance(Entity<CFLeadingDanceComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (!CanDance(user, target, ent.Owner))
            return;

        args.Handled = true;
        _conditions.NoteThreat(user, target);
        if (!_conditions.PassFlatCheck(user, target))
        {
            var cancel = new CFLeadingDanceMoveEvent(target, ent.Owner, 0, false);
            RaiseLocalEvent(user, ref cancel);
            return;
        }

        var degree = _conditions.RollSkill(user, target, "Performance", CFAbility.Charisma, CFDefenseType.Will);
        ResolveDance(user, target, ent.Owner, degree);
    }

    /// <summary>Apply a paid Performance check. Even an immune partner cannot prevent Bravado.</summary>
    public void ResolveDance(EntityUid user, EntityUid target, EntityUid source, CFDegree degree)
    {
        if (!_net.IsServer)
            return;

        _conditions.Bravado(user, degree);
        var paired = degree.IsSuccess();
        var feet = degree == CFDegree.CriticalSuccess ? 10 : 5;
        if (degree == CFDegree.CriticalFailure)
        {
            _conditions.KnockProne(user);
            _popup.PopupEntity(Loc.GetString("cf-leading-dance-stumble"), user, user);
            feet = 0;
        }
        else if (paired && _conditions.IsImmuneToTraits(target, _effects.SourceTraits(source)))
            feet = 0;

        var move = new CFLeadingDanceMoveEvent(target, source, feet, paired);
        RaiseLocalEvent(user, ref move);
    }
}
