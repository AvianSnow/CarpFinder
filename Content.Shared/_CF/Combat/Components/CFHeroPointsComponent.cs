namespace Content.Shared.CF.Combat;

/// <summary>One pool per player character per round. Only the server spends points. The alert shows the current balance.</summary>
[RegisterComponent]
public sealed partial class CFHeroPointsComponent : Component
{
    [DataField] public int Points = 1;
    [DataField] public bool Reroll;
}
