using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CF.Party;

/// <summary>
/// The party a creature belongs to. Members of one party cannot hurt each other, and share experience. Anyone outside
/// it can be hurt by monsters and Villains, and by another player only while both their parties have PvP on. Change
/// it through <see cref="CFPartySystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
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

    /// <summary>
    /// True while the party has PvP on: its members and those of another party with it on can hurt each other. Every
    /// member of a party holds the same value. A character in no party (<see cref="Party"/> empty) is a party of one
    /// and holds its own. Set through <see cref="CFPartySystem.SetPvp"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Pvp;

    /// <summary>
    /// When PvP turns off, after it was asked to. Zero is not turning off. It stays with a member who leaves, so
    /// leaving is no way out of a fight.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan PvpOffAt;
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
