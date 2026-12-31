using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using System.Linq;

namespace Content.Shared.CF.Combat;

public sealed partial class CFConditionSystem
{
    private const string BonMotPenalty = "CFBonMot";
    private const string BadQuip = "CFBonMotBackfire";

    public void BonMot(EntityUid user, EntityUid target, CFDegree degree)
    {
        if (degree.IsSuccess())
        {
            _bonuses.RemoveBonusesFrom(user, BadQuip);
            if (CompOrNull<CFCombatOptionsComponent>(user)?.WitPanache == true)
                GainPanache(user);
        }
        else if (degree != CFDegree.CriticalFailure)
            return;

        var victim = degree.IsSuccess() ? target : user;
        var source = degree.IsSuccess() ? BonMotPenalty : BadQuip;
        var value = degree == CFDegree.CriticalSuccess ? -3 : -2;
        _bonuses.AddBonus(victim, CFBonusStat.Will, CFBonusType.Status, value, 60f, source: source, label: Loc.GetString("cf-factor-bon-mot"));
        _bonuses.AddBonus(victim, CFBonusStat.Perception, CFBonusType.Status, value, 60f, source: source, label: Loc.GetString("cf-factor-bon-mot"));
    }

    public bool CanRetort(EntityUid user)
    {
        return TryComp(user, out CFBonusesComponent? bonuses)
            && bonuses.Bonuses.Any(b => b.Source == BonMotPenalty && b.Expires > _timing.CurTime)
            && EntityManager.System<ActionBlockerSystem>().CanSpeak(user);
    }

    public bool TryRetort(EntityUid user)
    {
        if (!_net.IsServer || !CanRetort(user) || !_actions.TrySpendActions(user, 1))
            return false;
        _bonuses.RemoveBonusesFrom(user, BonMotPenalty);
        return true;
    }

    public void DirtyTrick(EntityUid user, EntityUid target, CFDegree degree)
    {
        if (degree == CFDegree.CriticalFailure && !EntityManager.System<CFManeuverSystem>().TrySacrificeDirtyTrickWeapon(user))
            KnockProne(user);
        if (!degree.IsSuccess())
            return;

        if (CompOrNull<CFCombatOptionsComponent>(user)?.RascalPanache == true)
            GainPanache(user);
        if (IsImmune(target, CFConditionKind.Clumsy))
            return;
        var cond = EnsureComp<CFConditionComponent>(target);
        var until = degree == CFDegree.CriticalSuccess ? TimeSpan.MaxValue : _timing.CurTime + CFBonusSystem.Round;
        if (until > cond.TrickUntil)
        {
            cond.TrickUntil = until;
            Dirty(target, cond);
        }
    }

    public bool CanFixTrick(EntityUid user)
    {
        return CompOrNull<CFConditionComponent>(user)?.TrickUntil > _timing.CurTime
            && _hands.CountFreeHands(user) > 0 && EntityManager.System<ActionBlockerSystem>().CanInteract(user, user);
    }

    public bool TryFixTrick(EntityUid user)
    {
        if (!_net.IsServer || !CanFixTrick(user) || !_actions.TrySpendActions(user, 1))
            return false;
        var cond = Comp<CFConditionComponent>(user);
        cond.TrickUntil = TimeSpan.Zero;
        Dirty(user, cond);
        return true;
    }
}
