using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.CF.RollLog;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Chat;

/// <summary>Writes the server's roll and damage lines into the chat's Log.</summary>
public sealed partial class CFRollLogClientSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    [SubscribeNetworkEvent]
    private void OnRollLog(CFRollLogEvent ev)
    {
        _ui.GetUIController<ChatUIController>().AddCFLogLine(ev.Markup);
    }
}
