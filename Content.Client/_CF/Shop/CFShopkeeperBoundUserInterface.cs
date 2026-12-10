using Content.Client.CF.Character;
using Content.Shared.CF.Shop;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Shop;

/// <summary>The merchant's shop, opened on a shopkeeper and priced at their markup.</summary>
public sealed class CFShopkeeperBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFShopWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFShopWindow>();
        _window.Title = EntMan.GetComponentOrNull<MetaDataComponent>(Owner)?.EntityName ?? _window.Title;
        if (EntMan.TryGetComponent(Owner, out CFShopkeeperComponent? keeper))
            _window.Shop.Markup(keeper.Markup);

        _window.Shop.Checkout = lines =>
        {
            SendMessage(new CFShopkeeperBuyMessage(lines));
            Close();
        };
    }
}
