namespace Content.Shared.CF.Templates;

/// <summary>
/// The arithmetic of monster templates, with no game state: how far Elite and Weak move a level, the Hit Points they
/// add or take, the table some templates scale a weakness by, and the order templates apply in.
/// </summary>
public static class CFTemplateRules
{
    /// <summary>
    /// How many levels Elite or Weak moves a creature of <paramref name="level"/>. Monster Core: an elite of level -1
    /// or 0 goes up 2, and a weak creature of level 1 goes down 2; otherwise 1.
    /// </summary>
    public static int LevelStep(CFTemplateAdjustment kind, int level)
    {
        return kind switch
        {
            CFTemplateAdjustment.Elite => level <= 0 ? 2 : 1,
            CFTemplateAdjustment.Weak => level == 1 ? -2 : -1,
            _ => 0,
        };
    }

    /// <summary>The Hit Points an elite gains, or a weak creature loses, by the level it starts at.</summary>
    public static int HitPoints(CFTemplateAdjustment kind, int level)
    {
        return kind switch
        {
            CFTemplateAdjustment.Elite => level <= 1 ? 10 : level <= 4 ? 15 : level <= 19 ? 20 : 30,
            CFTemplateAdjustment.Weak => level <= 2 ? -10 : level <= 5 ? -15 : level <= 20 ? -20 : -30,
            _ => 0,
        };
    }

    /// <summary>A weakness or resistance that grows with level, as the ghost's: 3, 5, 10 or 15.</summary>
    public static int GhostTable(int level)
    {
        return level <= 3 ? 3 : level <= 8 ? 5 : level <= 13 ? 10 : 15;
    }

    /// <summary>The row of a level table for <paramref name="level"/>: the first it fits under, else the last. Null when empty.</summary>
    public static CFTemplateLevelRow? Row(List<CFTemplateLevelRow> table, int level)
    {
        if (table.Count == 0)
            return null;

        foreach (var row in table)
        {
            if (level <= row.MaxLevel)
                return row;
        }

        return table[^1];
    }

    /// <summary>
    /// Where a template sorts. Every other template first, by priority and then name; Elite and Weak last, because
    /// they adjust the finished creature.
    /// </summary>
    public static (int Group, int Priority, string Id) OrderKey(CFTemplateAdjustment kind, int priority, string id)
    {
        return (kind == CFTemplateAdjustment.None ? 0 : 1, priority, id);
    }

    /// <summary>Templates in the order they apply, whatever order they were put on in.</summary>
    public static List<CFMonsterTemplatePrototype> InOrder(IEnumerable<CFMonsterTemplatePrototype> templates)
    {
        var list = new List<CFMonsterTemplatePrototype>(templates);
        list.Sort((a, b) =>
        {
            var x = OrderKey(a.Adjustment, a.Priority, a.ID);
            var y = OrderKey(b.Adjustment, b.Priority, b.ID);
            var group = x.Group.CompareTo(y.Group);
            if (group != 0)
                return group;

            var priority = x.Priority.CompareTo(y.Priority);
            return priority != 0 ? priority : string.CompareOrdinal(x.Id, y.Id);
        });
        return list;
    }
}
