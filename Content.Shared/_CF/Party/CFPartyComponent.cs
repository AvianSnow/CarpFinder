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

    /// <summary>
    /// True for the one who leads the party: whoever started it, or whoever it passed to. Only the leader invites to
    /// it and removes from it. A party a job gives, such as Adventurers, has none. Set through
    /// <see cref="CFPartySystem.SetLeader"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Leader;
}

/// <summary>On every player character, and on nothing else.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFPlayerCharacterComponent : Component
{
}

/// <summary>
/// Put on a character by its job: it joins this party as it spawns, at round start or on a late join. This is how
/// every Adventurer starts in one party. Such a party has no leader, nobody is removed from it, and its name cannot
/// be taken (<c>CFPartyMenuServerSystem.JobParty</c>). A player who wants another starts one from the party menu.
/// </summary>
[RegisterComponent]
public sealed partial class CFJoinsPartyComponent : Component
{
    [DataField(required: true)]
    public string Party = string.Empty;
}
