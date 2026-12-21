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
        if (PlayerManager.LocalEntity is not { } buyer || !EntMan.TryGetComponent(Owner, out CFShopkeeperComponent? keeper))
        {
            Close();
            return;
        }

        var markup = EntMan.System<CFShopkeeperSystem>().MarkupFor((Owner, keeper), buyer);
        _window.Shop.Markup(markup);

        _window.Shop.Checkout = lines =>
        {
            SendMessage(new CFShopkeeperBuyMessage(lines, markup));
            Close();
        };
    }
}
