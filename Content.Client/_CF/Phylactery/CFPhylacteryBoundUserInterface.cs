using Content.Shared.CF.Phylactery;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Phylactery;

public sealed class CFPhylacteryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFPhylacteryWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFPhylacteryWindow>();
        _window.OnStartDeposit += () => SendMessage(new CFPhylacteryStartDepositMessage());
        _window.OnCancelDeposit += () => SendMessage(new CFPhylacteryCancelDepositMessage());
        _window.OnWithdraw += () => SendMessage(new CFPhylacteryWithdrawMessage());
        _window.OnRestoreTimer += () => SendMessage(new CFPhylacteryRestoreTimerMessage());
    }

    // The vaults are the player's own, so they come as a message to this player, not as the entity's shared state.
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is CFPhylacteryVaultsMessage vaults)
            _window?.SetVaults(vaults);
    }
}
