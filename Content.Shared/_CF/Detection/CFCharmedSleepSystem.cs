using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Detection;

/// <summary>Only the appearance is public. Each observer gets one secret check for this sleep.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFCharmedObjectComponent : Component
{
    public readonly Dictionary<EntityUid, bool> Fooled = new();
    public string OriginalName = "";
    public string OriginalDescription = "";
    public string? OriginalSize;
    public bool MagicSleep;
}

public sealed partial class CFCharmedSleepSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;

    public int Bonus(EntityUid user, CFCombatantComponent combat)
    {
        var extra = CFDefense.SkillRank(_prototypes, combat, "Deception") == CFProficiencyRank.Untrained
            ? combat.Level - CFDefense.Improvisation(combat) : 0;
        return extra + _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception", statusFloor: 4)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: "Deception");
    }

    public bool Fooled(EntityUid sleeper, CFCharmedObjectComponent charm, EntityUid observer)
    {
        if (observer == sleeper || !HasComp<CFCombatantComponent>(observer)
            || !TryComp(sleeper, out CFCombatantComponent? combat))
            return false;

        if (charm.Fooled.TryGetValue(observer, out var fooled))
            return fooled;

        var degree = _conditions.RollSkillAgainst(sleeper, "Deception", CFAbility.Charisma,
            _conditions.PerceptionDc(observer), out _, itemBonus: Bonus(sleeper, combat), secret: true);
        return charm.Fooled[observer] = degree.IsSuccess();
    }
}
