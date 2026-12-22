using Content.Client.Hands.Systems;
using Content.Client.Inventory;
using Content.Shared.CF.Input;
using Robust.Client.Input;
using Robust.Shared.Input.Binding;

namespace Content.Client.CF.Input;

/// <summary>
/// Puts CarpFinder's key functions in the input context a body uses, so their keys work while playing. Stock's
/// contexts are set up in <c>ContentContexts</c>, which is left alone.
/// </summary>
public sealed partial class CFInputSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ClientInventorySystem _inventory = default!;
    [Dependency] private HandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        var human = _input.Contexts.GetContext("human");
        human.AddFunction(CFKeyFunctions.CFTrip);
        human.AddFunction(CFKeyFunctions.CFHighJump);
        human.AddFunction(CFKeyFunctions.CFLongJump);
        human.AddFunction(CFKeyFunctions.CFHolsterBelt);
        human.AddFunction(CFKeyFunctions.CFHolsterBack);
        human.AddFunction(CFKeyFunctions.CFHolsterNeck);
        human.AddFunction(CFKeyFunctions.CFOtherHand);

        // Use the same predicted, server-validated interactions as clicking the HUD.
        CommandBinds.Builder
            .Bind(CFKeyFunctions.CFHolsterBelt, InputCmdHandler.FromDelegate(_ => _inventory.UIInventoryActivate("belt")))
            .Bind(CFKeyFunctions.CFHolsterBack, InputCmdHandler.FromDelegate(_ => _inventory.UIInventoryActivate("back")))
            .Bind(CFKeyFunctions.CFHolsterNeck, InputCmdHandler.FromDelegate(_ => _inventory.UIInventoryActivate("neck")))
            .Bind(CFKeyFunctions.CFOtherHand, InputCmdHandler.FromDelegate(_ => UseOtherHand()))
            .Register<CFInputSystem>();
    }

    private void UseOtherHand()
    {
        if (!_hands.TryGetPlayerHands(out var player))
            return;

        foreach (var id in _hands.EnumerateHands(player.Value.AsNullable()))
        {
            if (id == player.Value.Comp.ActiveHandId)
                continue;

            _hands.UIHandClick(player.Value, id);
            return;
        }
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<CFInputSystem>();
        base.Shutdown();
    }
}
