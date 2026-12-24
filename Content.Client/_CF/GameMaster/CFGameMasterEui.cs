using Content.Client.Eui;
using Content.Shared.CF.GameMaster;
using Content.Shared.Eui;

namespace Content.Client.CF.GameMaster;

/// <summary>The GM panel's window on the client. The server opens it by this name and checks every message.</summary>
public sealed partial class CFGameMasterEui : BaseEui
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly CFGameMasterWindow _window;

    public CFGameMasterEuiState? State { get; private set; }

    public CFGameMasterEui()
    {
        IoCManager.InjectDependencies(this);
        _window = new CFGameMasterWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnSelect += entity => SendMessage(new CFGmSelectMessage(entity));
        _window.OnRefresh += () => SendMessage(new CFGmRefreshMessage());
        _window.OnResolve += (number, approve) => SendMessage(new CFGmResolveMessage(number, approve));
        _window.OnGiveXp += (entity, amount, party) => SendMessage(new CFGmGiveXpMessage(entity, amount, party));
        _window.OnGiveCoins += (entity, copper) => SendMessage(new CFGmGiveCoinsMessage(entity, copper));
        _window.OnApplyBuild += (entity, build, species) => SendMessage(new CFGmApplyBuildMessage(entity, build, species));
        _window.OnGrantSpell += (entity, spell) => SendMessage(new CFGmGrantSpellMessage(entity, spell));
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
        if (state is not CFGameMasterEuiState gm)
            return;

        State = gm;
        _window.SetState(gm, _entities);
    }
}
