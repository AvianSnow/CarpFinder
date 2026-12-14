using Robust.Shared.Prototypes;

namespace Content.Shared.CF.GOAP;

/// <summary>
/// The tactical phases a creature fights in: a tree of directives over its goals, walked each think before a goal is
/// chosen. The leaf that holds says which combat goals it may pick and which it favours. Fleeing, healing, putting out
/// fire, going back to a lair, sieges, a companion's orders and the tribe's chores are never filtered.
/// </summary>
[Prototype("goapDirectives")]
public sealed partial class CFGOAPDirectivesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public CFGOAPDirective Root = new();
}

/// <summary>One phase. Its children are tried in order and the first that holds wins, down to a leaf.</summary>
[DataDefinition]
public sealed partial class CFGOAPDirective
{
    /// <summary>Its name, for the decision log.</summary>
    [DataField(required: true)]
    public string Id = string.Empty;

    /// <summary>All of these must hold for it.</summary>
    [DataField]
    public List<CFGOAPCondition> When = new();

    [DataField]
    public List<CFGOAPDirective> Children = new();

    /// <summary>
    /// The only combat goals (<see cref="CFGOAPGoalPrototype.Combat"/>) it may pick while this holds, kept in their
    /// own priority order. Unset leaves every one. Empty allows none.
    /// </summary>
    [DataField]
    public List<ProtoId<CFGOAPGoalPrototype>>? Goals;

    /// <summary>Priority added to goals while this holds.</summary>
    [DataField]
    public Dictionary<ProtoId<CFGOAPGoalPrototype>, float> Boost = new();

    /// <summary>Tactics to fight with while this holds, in place of its own.</summary>
    [DataField]
    public ProtoId<CFGOAPTacticsPrototype>? Tactics;
}

/// <summary>Walks a directive tree.</summary>
public static class CFGOAPDirectiveTree
{
    /// <summary>The deepest directive that holds, by first child that holds at each level. Null when the root fails.</summary>
    public static CFGOAPDirective? Resolve(CFGOAPDirective root, in CFGOAPBlackboard board)
    {
        if (!Holds(root, board))
            return null;

        var node = root;
        while (true)
        {
            CFGOAPDirective? next = null;
            foreach (var child in node.Children)
            {
                if (!Holds(child, board))
                    continue;

                next = child;
                break;
            }

            if (next == null)
                return node;

            node = next;
        }
    }

    private static bool Holds(CFGOAPDirective directive, in CFGOAPBlackboard board)
    {
        foreach (var condition in directive.When)
        {
            if (!condition.Holds(board))
                return false;
        }

        return true;
    }
}

/// <summary>Something a directive needs to hold, read from the blackboard.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class CFGOAPCondition
{
    public abstract bool Holds(in CFGOAPBlackboard board);
}

/// <summary>At least this many enemies near for each on its side.</summary>
public sealed partial class CFGOAPCondOutnumbered : CFGOAPCondition
{
    [DataField]
    public float Ratio = 2f;

    public override bool Holds(in CFGOAPBlackboard board) => board.Outnumbered >= Ratio;
}

/// <summary>An ally near is below this share of Hit Points.</summary>
public sealed partial class CFGOAPCondAllyBelow : CFGOAPCondition
{
    [DataField]
    public float Fraction = 0.5f;

    public override bool Holds(in CFGOAPBlackboard board) => board.LowestAlly != null && board.LowestAllyHealth < Fraction;
}

/// <summary>An ally near is down and dying.</summary>
public sealed partial class CFGOAPCondAllyDying : CFGOAPCondition
{
    public override bool Holds(in CFGOAPBlackboard board) => board.DyingAllies > 0;
}

/// <summary>It is below this share of its own Hit Points.</summary>
public sealed partial class CFGOAPCondSelfBelow : CFGOAPCondition
{
    [DataField]
    public float Fraction = 0.5f;

    public override bool Holds(in CFGOAPBlackboard board) => board.Health < Fraction;
}

public sealed partial class CFGOAPCondHasFact : CFGOAPCondition
{
    [DataField(required: true)]
    public CFGOAPFact Fact;

    public override bool Holds(in CFGOAPBlackboard board) => board.Has(Fact);
}

public sealed partial class CFGOAPCondNotFact : CFGOAPCondition
{
    [DataField(required: true)]
    public CFGOAPFact Fact;

    public override bool Holds(in CFGOAPBlackboard board) => !board.Has(Fact);
}

/// <summary>It has had a target for at least this long.</summary>
public sealed partial class CFGOAPCondSinceFightStart : CFGOAPCondition
{
    [DataField]
    public float Seconds = 6f;

    public override bool Holds(in CFGOAPBlackboard board) => board.SinceFightStart.TotalSeconds >= Seconds;
}
