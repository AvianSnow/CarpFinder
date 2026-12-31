using Content.Shared.Chat;
using Robust.Shared.Utility;

// The other half of a stock class, so it has the stock namespace.
namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>How many lines of the Log are kept. A fight writes several a second, and the history is replayed whole.</summary>
    public const int CFLogLines = 500;

    private int _cfLogLines;

    /// <summary>
    /// Adds a line to the Log. It skips what is done to speech: no highlighted words, bubbles or unread counts.
    /// </summary>
    public void AddCFLogLine(string markup)
    {
        // Others cut the history too, so at the limit the lines are counted again before the oldest one goes.
        if (++_cfLogLines > CFLogLines)
        {
            var kept = 0;
            var oldest = -1;
            for (var i = 0; i < History.Count; i++)
            {
                if (History[i].Msg.Channel != ChatChannel.Damage)
                    continue;

                kept++;
                if (oldest < 0)
                    oldest = i;
            }

            if (kept >= CFLogLines)
            {
                History.RemoveAt(oldest);
                kept--;
            }

            _cfLogLines = kept + 1;
        }

        var message = new ChatMessage(ChatChannel.Damage, FormattedMessage.RemoveMarkupPermissive(markup), markup, NetEntity.Invalid, null)
        {
            Read = true,
        };
        History.Add((_timing.CurTick, message));
        MessageAdded?.Invoke(message);
    }
}
