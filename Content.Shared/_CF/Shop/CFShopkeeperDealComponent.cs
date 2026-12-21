using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Shop;

[Serializable, NetSerializable]
public readonly record struct CFShopkeeperOffer(int Discount, TimeSpan Until);

/// <summary>One buyer's personal offers. Each NPC keeps its own terms.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFShopkeeperDealComponent : Component
{
    [AutoNetworkedField] public Dictionary<NetEntity, CFShopkeeperOffer> Offers = new();
}
