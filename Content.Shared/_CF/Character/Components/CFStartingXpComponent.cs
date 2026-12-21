namespace Content.Shared.CF.Character;

/// <summary>
/// Put on a character by its job: it starts with this much XP, and takes the levels on the Level Up tab. The Villain
/// has 4000, enough for level 5.
/// </summary>
[RegisterComponent]
public sealed partial class CFStartingXpComponent : Component
{
    [DataField]
    public int Xp;
}
