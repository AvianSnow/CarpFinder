using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Actions;

/// <summary>Earn Income, Player Core. Prices are in copper. See https://2e.aonprd.com/Actions.aspx?ID=2364.</summary>
public static class CFEarnIncome
{
    // One daily payout per round, with task and critical success rewards both capped at level 10.
    private static readonly (int Failure, int Trained, int Expert, int Master)[] Income =
    {
        (1, 5, 5, 5),
        (2, 20, 20, 20),
        (4, 30, 30, 30),
        (8, 50, 50, 50),
        (10, 70, 80, 80),
        (20, 90, 100, 100),
        (30, 150, 200, 200),
        (40, 200, 250, 250),
        (50, 250, 300, 300),
        (60, 300, 400, 400),
        (70, 400, 500, 600),
    };

    /// <summary>Experienced Professional, for Lore: no critical failure, and an expert earns twice as much from a failure.</summary>
    public static int ProfessionalPay(int level, CFProficiencyRank rank, CFDegree degree)
    {
        if (degree == CFDegree.CriticalFailure)
            return Pay(level, rank, CFDegree.Failure);

        var pay = Pay(level, rank, degree);
        return degree == CFDegree.Failure && rank >= CFProficiencyRank.Expert ? pay * 2 : pay;
    }

    public static int Pay(int level, CFProficiencyRank rank, CFDegree degree)
    {
        if (rank == CFProficiencyRank.Untrained || degree == CFDegree.CriticalFailure)
            return 0;
        var index = Math.Clamp(level, 0, Income.Length - 1);
        if (degree == CFDegree.Failure)
            return Income[index].Failure;
        if (degree == CFDegree.CriticalSuccess && index < Income.Length - 1)
            index++;

        return rank switch
        {
            CFProficiencyRank.Trained => Income[index].Trained,
            CFProficiencyRank.Expert => Income[index].Expert,
            _ => Income[index].Master,
        };
    }
}

[Serializable, NetSerializable]
public sealed partial class CFEarnIncomeDoAfterEvent : SimpleDoAfterEvent
{
    [DataField] public CFAbilitySkill Skill;
    [DataField] public int Level;
}
