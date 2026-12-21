using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Shop;

/// <summary>
/// A shopkeeper with no player in it, who stands in for a merchant while none is playing. Clicking them opens the
/// merchant's shop at <see cref="Markup"/> percent of the price. Nobody can harm one
/// (<c>CFFactionSystem.CanHarm</c>). <c>CFShopkeeperServerSystem</c> spawns them, sends them off and makes them talk.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFShopkeeperComponent : Component
{
    /// <summary>What they charge, in percent of an item's price.</summary>
    [DataField, AutoNetworkedField]
    public int Markup = 200;

    /// <summary>Active conversations. The shopkeeper waits for the last speaker before walking away.</summary>
    public readonly List<DoAfterId> Conversations = new();

    /// <summary>Said to someone who opens the shop.</summary>
    [DataField]
    public List<LocId> Greetings = new();

    /// <summary>Said now and then to whoever is near.</summary>
    [DataField]
    public List<LocId> Idle = new();

    /// <summary>Said after a sale.</summary>
    [DataField]
    public List<LocId> Farewells = new();

    /// <summary>Said as they leave because a merchant has come.</summary>
    [DataField]
    public LocId Leave = "cf-shopkeeper-leave";

    /// <summary>The least time between two lines, so they never fill the chat.</summary>
    [DataField]
    public TimeSpan LineCooldown = TimeSpan.FromSeconds(60);

    /// <summary>How much longer than the cooldown an idle line may wait, at most.</summary>
    [DataField]
    public TimeSpan IdleJitter = TimeSpan.FromSeconds(30);

    /// <summary>How near a player must be for an idle line: nobody is talked to when nobody is there.</summary>
    [DataField]
    public float IdleRange = 8f;

    /// <summary>The smoke left where they vanish.</summary>
    [DataField]
    public EntProtoId Puff = "CFSummonPuff";

    /// <summary>No line before this.</summary>
    [ViewVariables]
    public TimeSpan NextLine;

    /// <summary>When the next idle line is due, if nothing else was said first.</summary>
    [ViewVariables]
    public TimeSpan NextIdle;

    /// <summary>Set once they have said goodbye: they vanish at this time.</summary>
    [ViewVariables]
    public TimeSpan? LeaveAt;
}

/// <summary>
/// On a merchant spawn point: a shopkeeper stands here while no merchant is playing, and leaves when one comes.
/// </summary>
[RegisterComponent]
public sealed partial class CFShopkeeperSpawnComponent : Component
{
    [DataField]
    public EntProtoId Shopkeeper = "CFMobUristShopkeeper";

    /// <summary>How long no merchant must be playing before the shopkeeper comes back.</summary>
    [DataField]
    public TimeSpan ReturnDelay = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public EntityUid? Current;

    /// <summary>The shopkeeper may come back from this time on. Zero at round start, so one is there at once.</summary>
    [ViewVariables]
    public TimeSpan ReturnAt;
}

[Serializable, NetSerializable]
public enum CFShopkeeperUiKey : byte
{
    Key,
}

/// <summary>Buys the lines from a shopkeeper, at their markup.</summary>
[Serializable, NetSerializable]
public sealed class CFShopkeeperBuyMessage(List<CFShopPurchaseLine> lines, int shownMarkup) : BoundUserInterfaceMessage
{
    public readonly int ShownMarkup = shownMarkup;
    public readonly List<CFShopPurchaseLine> Lines = lines;
}
