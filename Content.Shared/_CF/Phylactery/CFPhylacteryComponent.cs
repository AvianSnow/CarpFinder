using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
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

    /// <summary>How long the deposit ritual takes. The character is held down and screaming for all of it.</summary>
    [DataField]
    public TimeSpan RitualTime = TimeSpan.FromSeconds(12);

    /// <summary>How often the character screams during the ritual.</summary>
    [DataField]
    public TimeSpan ScreamInterval = TimeSpan.FromSeconds(2);

    /// <summary>What holds the character down during the ritual. Nothing gets out of it.</summary>
    [DataField]
    public EntProtoId Hold = "CFPhylacteryHold";

    /// <summary>The character must stay this close to the Phylactery, in tiles.</summary>
    [DataField]
    public float RitualRange = 2f;

    /// <summary>The sigil drawn under the character for the ritual. It needs a <c>CFSigilVfx</c>.</summary>
    [DataField]
    public EntProtoId Sigil = "CFVfxEvilSigil";

    /// <summary>How often lightning leaps from the Phylactery to the character. It draws its <c>CFBeamVisual</c>.</summary>
    [DataField]
    public TimeSpan BoltInterval = TimeSpan.FromSeconds(1.5);

    /// <summary>What a bolt leaves on the character.</summary>
    [DataField]
    public EntProtoId Sparks = "EffectSparks";

    [DataField]
    public SoundSpecifier BoltSound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningshock.ogg");

    /// <summary>How often something laughs.</summary>
    [DataField]
    public TimeSpan LaughInterval = TimeSpan.FromSeconds(4);

    [DataField]
    public SoundSpecifier LaughSound = new SoundCollectionSpecifier("CFPhylacteryLaugh");

    /// <summary>Heard as the ritual takes hold.</summary>
    [DataField]
    public SoundSpecifier RitualSound = new SoundPathSpecifier("/Audio/Effects/demon_consume.ogg");

    /// <summary>The puff of smoke on the character as the ritual begins and as it is done.</summary>
    [DataField]
    public EntProtoId Smoke = "CFSummonPuff";

    /// <summary>The last bolt, as the character is taken apart.</summary>
    [DataField]
    public SoundSpecifier FinishSound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningbolt.ogg");
}

/// <summary>
/// On a character giving itself to a Phylactery. For as long as it is there the character lies prone, cannot stand,
/// is held fast and screams. The deposit happens when the ritual's time is up; ending it sooner banks nothing.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFPhylacteryRitualComponent : Component
{
    /// <summary>When it began, in game time. The window fills its bar from here.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan StartedAt;

    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(12);

    [ViewVariables]
    public EntityUid Phylactery;

    /// <summary>The player it is banked for. Kept from the start, so the deposit goes to whoever began it.</summary>
    [ViewVariables]
    public NetUserId User;

    /// <summary>The thing holding the character down.</summary>
    [ViewVariables]
    public EntityUid? Hold;

    [ViewVariables]
    public ushort DoAfter;

    [ViewVariables]
    public TimeSpan NextScream;

    /// <summary>The sigil under the character.</summary>
    [ViewVariables]
    public EntityUid? Sigil;

    [ViewVariables]
    public TimeSpan NextBolt;

    [ViewVariables]
    public TimeSpan NextLaugh;
}

/// <summary>What a Phylactery shows.</summary>
[Serializable, NetSerializable]
public enum CFPhylacteryVisuals : byte
{
    /// <summary>Someone is in its ritual: the blood runs.</summary>
    Active,
}

/// <summary>The ritual ran its time, or was broken off.</summary>
[Serializable, NetSerializable]
public sealed partial class CFPhylacteryRitualDoAfterEvent : SimpleDoAfterEvent;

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

/// <summary>
/// The player confirmed a deposit: begin the ritual. When it has run its time the character's XP and coins are banked,
/// less the fee, and it goes back to level 1.
/// </summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryStartDepositMessage : BoundUserInterfaceMessage;

/// <summary>Break the ritual off. Nothing is banked.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryCancelDepositMessage : BoundUserInterfaceMessage;

/// <summary>Take everything out of the vault of the character's class.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryWithdrawMessage : BoundUserInterfaceMessage;

/// <summary>Start the day's countdown over. Decay already owed is still taken.</summary>
[Serializable, NetSerializable]
public sealed class CFPhylacteryRestoreTimerMessage : BoundUserInterfaceMessage;
