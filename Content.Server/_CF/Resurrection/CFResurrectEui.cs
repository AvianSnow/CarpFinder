using Content.Server.EUI;
using Content.Shared.CF.Resurrection;
using Content.Shared.Eui;
using Content.Shared.Ghost;

namespace Content.Server.CF.Resurrection;

/// <summary>
/// Asks a ghost whether it wants to come back to its body, before a Resurrection Gem is rolled for it. The client's
/// half has the same name and shows stock's return-to-body window.
/// </summary>
public sealed class CFResurrectEui : BaseEui
{
    private readonly CFResurrectionSystem _system;
    private readonly Entity<CFResurrectionGemComponent> _gem;

    public CFResurrectEui(CFResurrectionSystem system, Entity<CFResurrectionGemComponent> gem)
    {
        _system = system;
        _gem = gem;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        _system.Answer(_gem, msg is ReturnToBodyMessage { Accepted: true });
        Close();
    }
}
