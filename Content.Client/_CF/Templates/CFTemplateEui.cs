using Content.Client.Eui;
using Content.Shared.CF.Templates;
using Content.Shared.Eui;

namespace Content.Client.CF.Templates;

/// <summary>The template window on the client. The server opens it by this name and checks every message.</summary>
public sealed partial class CFTemplateEui : BaseEui
{
    private readonly CFTemplateWindow _window;

    public CFTemplateEui()
    {
        _window = new CFTemplateWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnSet += (id, on) => SendMessage(new CFTemplateSetMessage(id, on));
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        // The server closed it: no need to tell the server.
        _window.OnClose -= OnWindowClosed;
        _window.Close();
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());

    public override void HandleState(EuiStateBase state)
    {
        if (state is CFTemplateEuiState templates)
            _window.SetState(templates);
    }
}
