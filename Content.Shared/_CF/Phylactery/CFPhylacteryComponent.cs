using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Phylactery;

/// <summary>
/// A vessel a character can pour their XP and coins into. What it holds is kept in the database between rounds, one
/// vault for each class a player has banked with. Depositing costs a tenth and sends the character back to level 1,
/// and what is banked loses a hundredth each day until the player comes back to it.
/// </summary>
[RegisterComponent]
public sealed partial class CFPhylacteryComponent : Component
{
    [DataField]
    public SoundSpecifier DepositSound = new SoundPathSpecifier("/Audio/Magic/staff_healing.ogg");

    [DataField]
    public SoundSpecifier WithdrawSound = new SoundCollectionSpecifier("CFCoins");
}

[Serializable, NetSerializable]
public enum CFPhylacteryUiKey : byte
{
    Key,
}

/// <summary>One class's vault as the window shows it.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryVaultRow(string classId, long xp, long copper, TimeSpan untilDecay)
{
    public readonly string ClassId = classId;
    public readonly long Xp = xp;
    public readonly long Copper = copper;

    /// <summary>How long until it next loses a hundredth, counted from when this was sent.</summary>
    public readonly TimeSpan UntilDecay = untilDecay;
}

/// <summary>
/// A player's vaults, sent to that player alone. A window's state is shared by everyone looking at the entity, and
/// this is nobody else's business.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryVaultsMessage(string? classId, List<CFPhylacteryVaultRow> vaults)
    : BoundUserInterfaceMessage
{
    /// <summary>The class of the character at the Phylactery, the only vault it can touch. Null if it has none.</summary>
    public readonly string? ClassId = classId;

    public readonly List<CFPhylacteryVaultRow> Vaults = vaults;
}

/// <summary>Bank all the character's XP and coins, less the fee, and go back to level 1.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryDepositMessage : BoundUserInterfaceMessage;

/// <summary>Take everything out of the vault of the character's class.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryWithdrawMessage : BoundUserInterfaceMessage;

/// <summary>Start the day's countdown over. Decay already owed is still taken.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryRestoreTimerMessage : BoundUserInterfaceMessage;
