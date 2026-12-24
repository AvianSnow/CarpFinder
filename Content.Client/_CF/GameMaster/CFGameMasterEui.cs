using Content.Client.Eui;
using Content.Shared.CF.GameMaster;
using Content.Shared.Eui;

namespace Content.Client.CF.GameMaster;

/// <summary>The GM panel's window on the client. The server opens it by this name.</summary>
public sealed class CFGameMasterEui : BaseEui
{
    public CFGameMasterEuiState? State { get; private set; }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CFGameMasterEuiState gm)
            State = gm;
    }
}
