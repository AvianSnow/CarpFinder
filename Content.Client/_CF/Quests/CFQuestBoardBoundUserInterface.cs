using Content.Shared.CF.Quests;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Quests;

public sealed class CFQuestBoardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFQuestBoardWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFQuestBoardWindow>();
        _window.OnTake += id => SendMessage(new CFQuestTakeMessage(id));
        _window.OnReprint += id => SendMessage(new CFQuestReprintMessage(id));
        _window.OnAbandon += id => SendMessage(new CFQuestAbandonMessage(id));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CFQuestBoardState board)
            _window?.UpdateState(board);
    }
}
