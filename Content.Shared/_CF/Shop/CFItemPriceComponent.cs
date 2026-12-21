namespace Content.Shared.CF.Shop;

/// <summary>Shop price in copper. 100 copper is 1 gp. Read from the entity prototype.</summary>
[RegisterComponent]
public sealed partial class CFItemPriceComponent : Component
{
    [DataField]
    public int Copper;

    /// <summary>
    /// Treasure: gems, art objects, raw materials and monster parts. The dungeon wizard's cleanup never takes it.
    /// Who buys it still pays their usual share of its worth.
    /// </summary>
    [DataField]
    public bool FullResale;

    /// <summary>Keep its treasure value and resale price, but omit it from shop stock.</summary>
    [DataField]
    public bool LootOnly;

    /// <summary>
    /// Which of the shop's filters lists it, when the shop would guess wrong: a full quiver is ammunition, not a
    /// container. Left out, the shop works it out from the item's other components.
    /// </summary>
    [DataField]
    public CFShopCategory? Category;
}
