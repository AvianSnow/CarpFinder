using Robust.Shared.GameStates;

namespace Content.Shared.CF.Party;

/// <summary>
/// The party a creature belongs to. Members of one party cannot hurt each other, and share experience. Anyone outside
/// it can be hurt: a party is the only protection between players. Change it through <see cref="CFPartySystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFPartyComponent : Component
{
    /// <summary>The party's name. Empty is no party.</summary>
    [DataField, AutoNetworkedField]
    public string Party = string.Empty;
}

/// <summary>On every player character, and on nothing else.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFPlayerCharacterComponent : Component
{
}

/// <summary>
/// Put on a character by its job: it joins this party as it spawns. A stand-in until players make parties themselves
/// from the party menu, which is how every Adventurer is one party for now.
/// </summary>
[RegisterComponent]
public sealed partial class CFJoinsPartyComponent : Component
{
    [DataField(required: true)]
    public string Party = string.Empty;
}
