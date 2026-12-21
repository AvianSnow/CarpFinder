using Content.Shared.CF.Traits;

namespace Content.Shared.CF.Effects;

/// <summary>What this creature has learned about particular opponents. Kept until daily preparation.</summary>
[RegisterComponent]
public sealed partial class CFCreatureKnowledgeComponent : Component
{
    // An expired or spent entry still prevents another use on this creature today.
    public Dictionary<EntityUid, TimeSpan> Whispers = new();
}

public sealed partial class CFBonusSystem
{
    public bool TryWhisper(EntityUid user, EntityUid target)
    {
        return EnsureComp<CFCreatureKnowledgeComponent>(user).Whispers.TryAdd(target, _timing.CurTime + Round);
    }

    /// <summary>Only a roll against this foe can spend the bonus. Keep any better status bonus already in the roll.</summary>
    public int TakeKnowledgeBonus(EntityUid user, EntityUid target, string? skill = null, CFBonusStat? also = null)
    {
        if (!TryComp(user, out CFCreatureKnowledgeComponent? knowledge)
            || !knowledge.Whispers.TryGetValue(target, out var end) || end <= _timing.CurTime)
            return 0;

        knowledge.Whispers[target] = TimeSpan.Zero;
        var stat = skill == null ? CFBonusStat.AttackRoll : CFBonusStat.SkillChecks;
        var traits = skill == null ? CompOrNull<CFTraitComponent>(target)?.Traits : null;
        return Total(user, stat, also, traits, skill, statusFloor: 2) - Total(user, stat, also, traits, skill);
    }
}
