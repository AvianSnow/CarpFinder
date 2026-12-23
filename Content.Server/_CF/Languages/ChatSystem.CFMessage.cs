using Content.Shared.CF.Spells;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    // Intercept the explicit prefix even after expiry, so a failed private reply never goes to local chat.
    private bool CFSendMessage(EntityUid source, string line)
    {
        if (!CFMessageSystem.TryReadLine(line, out var words))
            return false;

        if (words.Length == 0 || !_actionBlocker.CanSpeak(source))
            return true;

        var message = SanitizeInGameICMessage(source, words, out _, false, false, false);
        if (string.IsNullOrWhiteSpace(message))
            return true;
        message = TransformSpeech(source, message);
        if (string.IsNullOrWhiteSpace(message))
            return true;

        if (!EntityManager.System<CFMessageSystem>().TrySend(source, out var target))
        {
            EntityManager.System<SharedPopupSystem>().PopupEntity(Loc.GetString("cf-message-unavailable"), source, source);
            return true;
        }

        var speech = CFGetSpeech(source, message);
        foreach (var recipient in new[] { source, target })
        {
            if (!TryComp(recipient, out ActorComponent? actor))
                continue;
            var text = CFIsForeign(speech, recipient) ? speech!.Garbled : speech?.Tagged ?? message;
            var wrapped = Loc.GetString("cf-message-line", ("speaker", FormattedMessage.EscapeText(Name(source))),
                ("message", FormattedMessage.EscapeText(text)));
            _chatManager.ChatMessageToOne(ChatChannel.Whisper, text, wrapped, source, false, actor.PlayerSession.Channel,
                author: CompOrNull<ActorComponent>(source)?.PlayerSession.UserId);
        }

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Message spell from {source} to {target}: {message}");
        return true;
    }
}
