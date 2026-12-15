using System.Text;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Party;

/// <summary>What the party menu and the server agree on about a party's name.</summary>
public static class CFPartyRules
{
    public const int MaxNameLength = 32;

    /// <summary>Pending invites one character can hold. Later ones are refused.</summary>
    public const int MaxInvites = 10;

    /// <summary>How long PvP stays on after it is switched off, so nobody switches their way out of a fight.</summary>
    public const int PvpOffSeconds = 30;

    /// <summary>A name as it will be stored, or null when it cannot be one. It comes from a client.</summary>
    public static string? CleanName(string? name)
    {
        if (name == null)
            return null;

        name = name.Trim();
        if (name.Length == 0 || name.Length > MaxNameLength)
            return null;

        foreach (var c in name)
        {
            if (char.IsControl(c))
                return null;
        }

        return name;
    }
}

public enum CFPartyStatus : byte
{
    Alive,
    Dying,
    Dead,
}

/// <summary>One row of the party menu.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyMemberState
{
    public NetEntity Entity;
    public string Name = string.Empty;

    /// <summary>Level and class, already in words. Empty for a body with neither.</summary>
    public string Info = string.Empty;

    public CFPartyStatus Status;

    /// <summary>The player this state was sent to.</summary>
    public bool IsSelf;

    public bool IsLeader;
}

/// <summary>An invite the player has not answered yet.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyInviteState
{
    public NetEntity From;
    public string Name = string.Empty;

    /// <summary>The inviter's party. Empty when accepting would make a new one.</summary>
    public string Party = string.Empty;

    /// <summary>The inviter's party has PvP on, and accepting turns it on for the one who joins.</summary>
    public bool Pvp;
}

/// <summary>The party menu, a window on the player's own character.</summary>
[Serializable, NetSerializable]
public enum CFPartyMenuUiKey : byte
{
    Key,
}

/// <summary>
/// Server to client: everything the party menu shows. Sent as the window opens and whenever any of it changes,
/// never on a timer.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFPartyMenuState : BoundUserInterfaceState
{
    /// <summary>False for a body that cannot be in a party from the menu: a ghost, or a monster.</summary>
    public bool CanUse;

    /// <summary>The party's name. Empty is no party, and then <see cref="Members"/> is the player alone.</summary>
    public string Party = string.Empty;

    /// <summary>
    /// The player may invite: they lead the party, have none yet, or are in one a job gives, such as Adventurers,
    /// which has no leader.
    /// </summary>
    public bool CanInvite;

    /// <summary>The player may remove other members: only a party's leader. Anyone can leave.</summary>
    public bool CanRemove;

    /// <summary>PvP is on for the player's party, or for the player alone when they have none.</summary>
    public bool Pvp;

    /// <summary>Seconds until PvP turns off, after it was asked to. 0 when it is not turning off.</summary>
    public int PvpOffIn;

    /// <summary>The player may switch PvP: they lead the party or have none. Never in a party a job gives.</summary>
    public bool CanSetPvp;

    /// <summary>Why the player may not switch PvP, in words. Empty when they may.</summary>
    public string PvpHint = string.Empty;

    public List<CFPartyMemberState> Members = new();
    public List<CFPartyInviteState> Invites = new();

    /// <summary>The member and invite rows as text, to tell whether they need drawing again.</summary>
    public string RowSignature()
    {
        var text = new StringBuilder();
        text.Append(CanUse).Append(CanRemove).Append('\n').Append(Party).Append('\n');
        foreach (var member in Members)
        {
            text.Append(member.Entity.Id).Append('\t')
                .Append(member.Name).Append('\t')
                .Append(member.Info).Append('\t')
                .Append((int) member.Status).Append('\t')
                .Append(member.IsSelf).Append(member.IsLeader).Append('\n');
        }

        text.Append('\n');
        foreach (var invite in Invites)
        {
            text.Append(invite.From.Id).Append('\t').Append(invite.Name).Append('\t')
                .Append(invite.Party).Append('\t').Append(invite.Pvp).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Everything the window shows as text: the server sends nothing when it has not changed.</summary>
    public string Signature()
    {
        return $"{RowSignature()}{CanInvite}{Pvp}{PvpOffIn}{CanSetPvp}\t{PvpHint}";
    }
}

/// <summary>Server to client: how the last request went, in words.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyNoticeMessage(string notice) : BoundUserInterfaceMessage
{
    public readonly string Notice = notice;
}

/// <summary>Client to server: invite the player character with this name, or the one name it is part of.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyInviteMessage(string name) : BoundUserInterfaceMessage
{
    public readonly string Name = name;
}

/// <summary>Client to server: accept or decline an invite.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyAnswerInviteMessage(NetEntity from, bool accept) : BoundUserInterfaceMessage
{
    public readonly NetEntity From = from;
    public readonly bool Accept = accept;
}

/// <summary>Client to server: take this member out of the party the sender leads. Naming yourself is leaving.</summary>
[Serializable, NetSerializable]
public sealed class CFPartyRemoveMessage(NetEntity member) : BoundUserInterfaceMessage
{
    public readonly NetEntity Member = member;
}

/// <summary>
/// Client to server: start a party of this name with the sender alone in it, as its leader. They leave the party
/// they were in, and nobody comes with them.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFPartyNewMessage(string name) : BoundUserInterfaceMessage
{
    public readonly string Name = name;
}

/// <summary>
/// Client to server: switch PvP for the sender's party, or for the sender alone when they have none. On is at once,
/// and also keeps on a PvP that was turning off. Off takes <see cref="CFPartyRules.PvpOffSeconds"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFPartySetPvpMessage(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}
