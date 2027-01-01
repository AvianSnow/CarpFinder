using Content.Shared.CF.Companions;

namespace Content.Server.CF.Companions;

/// <summary>
/// Someone whose build gives them a pet, with a record of each. Kept up by <see cref="CFCompanionCallSystem.Refresh"/>,
/// which works it out again after a reset to level 1.
/// </summary>
[RegisterComponent]
public sealed partial class CFPetOwnerComponent : Component
{
    [DataField]
    public List<CFOwnedPet> Pets = new();
}

/// <summary>A character has at most one pet of each kind.</summary>
[DataDefinition]
public sealed partial class CFOwnedPet
{
    [DataField]
    public CFPetKind Kind;

    /// <summary>The <c>cfPet</c> it is. Empty until its owner has chosen.</summary>
    [DataField]
    public string PetId = string.Empty;

    /// <summary>The name its owner gave it, if any.</summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>Since when it has been too far off to see. Null while it is close.</summary>
    [ViewVariables]
    public TimeSpan? AwaySince;
}
