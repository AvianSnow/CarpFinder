using Content.Shared.Chat;

// The other half of a stock class, so it has the stock namespace.
namespace Content.Client.UserInterface.Systems.Chat.Widgets;

/// <summary>The two views of the chat: Chat, which the filters decide, and Log, which is only rolls and damage.</summary>
public partial class ChatBox
{
    /// <summary>Whether the chat shows the Log in place of what is said.</summary>
    public bool CFShowsLog { get; private set; }

    private void InitializeCFViews()
    {
        CFChatView.OnPressed += _ => SetCFView(false);
        CFLogView.OnPressed += _ => SetCFView(true);
        _controller.FilterableChannelsChanged += OnCFChannelsChanged;
        OnCFChannelsChanged(_controller.FilterableChannels);
    }

    public void SetCFView(bool log)
    {
        CFChatView.Pressed = !log;
        CFLogView.Pressed = log;
        if (CFShowsLog == log)
            return;

        CFShowsLog = log;
        Repopulate();
        Contents.ScrollToBottom();
    }

    private bool CFShows(ChatChannel channel)
    {
        return CFShowsLog ? channel == ChatChannel.Damage : ChatInput.FilterButton.Popup.IsActive(channel);
    }

    /// <summary>There is nothing to log in the lobby, so the buttons are only there in a round.</summary>
    private void OnCFChannelsChanged(ChatChannel channels)
    {
        var inRound = (channels & ChatChannel.Damage) != 0;
        CFViews.Visible = inRound;
        if (!inRound)
            SetCFView(false);
    }
}
