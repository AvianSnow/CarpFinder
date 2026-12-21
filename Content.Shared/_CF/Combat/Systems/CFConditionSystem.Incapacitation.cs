using Content.Shared.CF.Factions;
using Content.Shared.Interaction.Events;

namespace Content.Shared.CF.Combat;

/// <summary>Limits the party check on a threat to creatures currently fascinated.</summary>
[RegisterComponent]
public sealed partial class CFFascinatedComponent : Component;

public sealed partial class CFConditionSystem
{
    public bool Incapacitated(EntityUid uid) => Has(uid, CFConditionKind.Stunned) || Petrified(uid);

    [SubscribeLocalEvent]
    private void OnConsciousAttempt(Entity<CFConditionComponent> ent, ref ConsciousAttemptEvent args)
    {
        if (Incapacitated(ent.Owner))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnAttackAttempt(Entity<CFConditionComponent> ent, ref AttackAttemptEvent args)
    {
        if (Incapacitated(ent.Owner))
            args.Cancel();
    }

    /// <summary>Attacking a fascinated creature or its allies breaks concentration even on a miss.</summary>
    public void NoteThreat(EntityUid attacker, EntityUid target)
    {
        if (!_net.IsServer || attacker == target)
            return;

        var query = EntityQueryEnumerator<CFFascinatedComponent>();
        while (query.MoveNext(out var watcher, out _))
        {
            if (watcher == target || EntityManager.System<CFFactionSystem>().GetAlliance(watcher, target) == CFAlliance.Party)
                EndCondition(watcher, CFConditionKind.Fascinated);
        }
    }
}
