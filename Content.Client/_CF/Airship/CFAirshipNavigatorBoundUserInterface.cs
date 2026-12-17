using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Airship;

public sealed class CFAirshipNavigatorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFAirshipNavigatorWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFAirshipNavigatorWindow>();
        _window.OnPick += adventure => SendMessage(new CFAirshipNavigatorPickMessage(adventure));
        _window.OnReturn += () => SendMessage(new CFAirshipNavigatorReturnMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CFAirshipNavigatorState navigator)
            _window?.UpdateState(navigator);
    }
}
