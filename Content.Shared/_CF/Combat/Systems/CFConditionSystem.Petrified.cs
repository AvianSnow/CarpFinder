using Content.Shared.Eye.Blinding.Systems;

namespace Content.Shared.CF.Combat;

public sealed partial class CFConditionSystem
{
    public const int StoneAc = 9;
    public const int StoneHardness = 8;

    public bool Petrified(EntityUid uid) => Has(uid, CFConditionKind.Petrified);

    private void RefreshStone(EntityUid uid)
    {
        RefreshMaxActions(uid);
        _speed.RefreshMovementSpeedModifiers(uid);
        EntityManager.System<BlindableSystem>().UpdateIsBlind(uid);
    }

    [SubscribeLocalEvent]
    private void OnSeeAttempt(EntityUid uid, CFConditionComponent cond, CanSeeAttemptEvent args)
    {
        if (cond.Values.ContainsKey(CFConditionKind.Petrified))
            args.Cancel();
    }

    public void BreakStatue(EntityUid target, EntityUid attacker)
    {
        if (!_net.IsServer || !Petrified(target))
            return;

        EndCondition(target, CFConditionKind.Petrified);
        EntityManager.System<CFDyingSystem>().Kill(target, attacker);
    }
}
