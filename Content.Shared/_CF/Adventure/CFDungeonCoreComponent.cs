using Robust.Shared.GameStates;

namespace Content.Shared.CF.Adventure;

/// <summary>
/// The crystal at the end of an adventure. Breaking it gives <see cref="Xp"/> to the group: every character on the
/// core's floors, and aboard the airship that brought them. On a player-made map, set <see cref="Xp"/> with VV
/// while mapping, and it saves with the map.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFDungeonCoreComponent : Component
{
    /// <summary>
    /// What each character in the group gains. A character behind the group's highest level gains double,
    /// as company XP does. The default is GM Core's major accomplishment.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int Xp = 80;
}
