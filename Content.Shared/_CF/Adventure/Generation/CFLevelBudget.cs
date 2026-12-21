namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// How many levels a world has above its ground and below it (the sky level is not counted). A village's buildings
/// have at most <see cref="Above"/> storeys, and dig a cellar only where <see cref="Below"/> is at least 1.
/// </summary>
public readonly record struct CFLevelBudget(int Above, int Below)
{
    /// <summary>Three storeys and one basement: what a village was built with before worlds had budgets.</summary>
    public static readonly CFLevelBudget Default = new(3, 1);
}
