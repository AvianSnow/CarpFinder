using Content.Shared.CF.Character;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.GameMaster;

/// <summary>What the GM panel shows: every player character in the round, which one is selected, and the last result.</summary>
[Serializable, NetSerializable]
public sealed class CFGameMasterEuiState(
    List<CFGmPlayerRow> players,
    NetEntity? selected,
    string? notice,
    CFCharacterBuildData? selectedBuild = null,
    string? selectedSpecies = null) : EuiStateBase
{
    public readonly List<CFGmPlayerRow> Players = players;
    public readonly NetEntity? Selected = selected;
    public readonly string? Notice = notice;

    /// <summary>
    /// The chosen character's build and species, as the server has them now. The Edit build tab starts from these, not
    /// from entity state, which reaches the client later and only while the character is in view.
    /// </summary>
    public readonly CFCharacterBuildData? SelectedBuild = selectedBuild;
    public readonly string? SelectedSpecies = selectedSpecies;
}

/// <summary>One player character, as the panel's sidebar and header show it.</summary>
[Serializable, NetSerializable]
public sealed record CFGmPlayerRow(
    NetEntity Entity,
    string Name,
    string Player,
    string Ancestry,
    string Heritage,
    string Background,
    string Class,
    int Level,
    int Hp,
    int MaxHp,
    int TotalXp,
    int CarriedCopper,
    string? Party,
    CFGmRequest? Request);

/// <summary>A retraining request waiting for a GM. A character holds at most one.</summary>
[Serializable, NetSerializable]
public sealed record CFGmRequest(int Number, int Level, CFLevelSlot Slot, string From, string To);

/// <summary>Show this character's sheet, or none.</summary>
[Serializable, NetSerializable]
public sealed class CFGmSelectMessage(NetEntity? entity) : EuiMessageBase
{
    public readonly NetEntity? Entity = entity;
}

/// <summary>Build the player list again.</summary>
[Serializable, NetSerializable]
public sealed class CFGmRefreshMessage : EuiMessageBase;

/// <summary>Approve or decline a retraining request.</summary>
[Serializable, NetSerializable]
public sealed class CFGmResolveMessage(int number, bool approve) : EuiMessageBase
{
    public readonly int Number = number;
    public readonly bool Approve = approve;
}

/// <summary>XP to one character, or to its whole party.</summary>
[Serializable, NetSerializable]
public sealed class CFGmGiveXpMessage(NetEntity entity, int amount, bool party) : EuiMessageBase
{
    public readonly NetEntity Entity = entity;
    public readonly int Amount = amount;
    public readonly bool Party = party;
}

/// <summary>Coins, in copper, to one character.</summary>
[Serializable, NetSerializable]
public sealed class CFGmGiveCoinsMessage(NetEntity entity, int copper) : EuiMessageBase
{
    public readonly NetEntity Entity = entity;
    public readonly int Copper = copper;
}

/// <summary>Rebuild the character at level 1 on this build and species, keeping its total XP.</summary>
[Serializable, NetSerializable]
public sealed class CFGmApplyBuildMessage(NetEntity entity, CFCharacterBuildData build, string species) : EuiMessageBase
{
    public readonly NetEntity Entity = entity;
    public readonly CFCharacterBuildData Build = build;
    public readonly string Species = species;
}

/// <summary>Give the character a spell, outside its build.</summary>
[Serializable, NetSerializable]
public sealed class CFGmGrantSpellMessage(NetEntity entity, string spell) : EuiMessageBase
{
    public readonly NetEntity Entity = entity;
    public readonly string Spell = spell;
}
