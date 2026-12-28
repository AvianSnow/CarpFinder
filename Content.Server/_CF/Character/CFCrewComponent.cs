namespace Content.Server.CF.Character;

/// <summary>
/// The airship crew a character last flew with. What it meets is built for them, and in the party its job gave it, only
/// they share its XP (<see cref="CFExperienceSystem.SignOn"/>).
/// </summary>
[RegisterComponent]
public sealed partial class CFCrewComponent : Component
{
    [DataField]
    public int Voyage;
}
