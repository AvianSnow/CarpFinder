using Content.Shared.CF.Actions;

namespace Content.Shared.CF.Combat;

/// <summary>Track each shooter's expiry separately, including shots against multiple targets.</summary>
[RegisterComponent]
public sealed partial class CFAssistingShotComponent : Component
{
    public readonly Dictionary<EntityUid, int> Shooters = new();
    public readonly HashSet<EntityUid> Targets = new();
}

public sealed partial class CFConditionSystem
{
    public void AssistingShot(EntityUid shooter, EntityUid target, bool critical)
    {
        var bonuses = EnsureComp<CFAssistingShotComponent>(target).Shooters;
        bonuses.TryGetValue(shooter, out var previous);
        bonuses[shooter] = Math.Max(previous, critical ? 2 : 1);
        EnsureComp<CFAssistingShotComponent>(shooter).Targets.Add(target);
    }

    [SubscribeLocalEvent]
    private void OnShooterRefilled(Entity<CFAssistingShotComponent> ent, ref CFTurnRefilledEvent args)
    {
        foreach (var target in ent.Comp.Targets)
            CompOrNull<CFAssistingShotComponent>(target)?.Shooters.Remove(ent.Owner);
        ent.Comp.Targets.Clear();
    }

    private int TakeAssistingShot(EntityUid attacker, EntityUid target)
    {
        if (!TryComp(target, out CFAssistingShotComponent? shots))
            return 0;

        var best = 0;
        // All eligible shots are spent by this roll, but only the best bonus applies.
        foreach (var (shooter, bonus) in shots.Shooters)
        {
            if (shooter == attacker)
                continue;

            shots.Shooters.Remove(shooter);
            if (TryComp(shooter, out CFAssistingShotComponent? source) && source.Targets.Remove(target))
                best = Math.Max(best, bonus);
        }
        return best;
    }
}
