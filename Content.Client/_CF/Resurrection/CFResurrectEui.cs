using Content.Client.Eui;
using Content.Client.Ghost.UI;
using Content.Shared.Ghost;
using JetBrains.Annotations;
using Robust.Client.Graphics;

namespace Content.Client.CF.Resurrection;

/// <summary>
/// A ghost is asked whether it wants to be resurrected, in stock's return-to-body window. The server's half has the
/// same name.
/// </summary>
[UsedImplicitly]
public sealed class CFResurrectEui : BaseEui
{
    private readonly ReturnToBodyMenu _menu;
    private bool _answered;

    public CFResurrectEui()
    {
        _menu = new ReturnToBodyMenu();
        _menu.DenyButton.OnPressed += _ => Send(false);
        _menu.AcceptButton.OnPressed += _ => Send(true);
    }

    private void Send(bool accepted)
    {
        if (!_answered)
            SendMessage(new ReturnToBodyMessage(accepted));

        _answered = true;
        _menu.Close();
    }

    public override void Opened()
    {
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
        _menu.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _menu.Close();
    }
}
