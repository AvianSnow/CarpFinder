using Content.Shared.CF.Adventure;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Adventure;

public sealed class CFAirshipYardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFAirshipYardWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFAirshipYardWindow>();
        _window.OnCall += airship => SendMessage(new CFAirshipYardCallMessage(airship));
    }
}
