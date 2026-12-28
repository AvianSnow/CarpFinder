using System.Diagnostics.CodeAnalysis;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Party;
using Content.Shared.CF.SendingStone;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Speech;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Replays;
using Robust.Shared.Utility;

namespace Content.Server.CF.SendingStone;

/// <summary>
/// Sending stones. The stock chat has already read the channel from the line's prefix and whispered the words to those
/// close by; this takes the line on to the other stones. It is not stock's radio, which needs a powered server and
/// knows nothing of languages.
/// </summary>
public sealed partial class CFSendingStoneSystem : EntitySystem
{
    [Dependency] private CFLanguageSystem _languages = default!;
    [Dependency] private CFPartySystem _party = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IReplayRecordingManager _replay = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const string Slot = "ears";

    private static readonly ProtoId<RadioChannelPrototype> PartyChannel = "CFSendingParty";

    /// <summary>The stone this creature wears. One in a hand or a bag does nothing.</summary>
    public bool TryGetStone(EntityUid mob, [NotNullWhen(true)] out EntityUid? stone)
    {
        return _inventory.TryGetSlotEntity(mob, Slot, out stone) && HasComp<CFSendingStoneComponent>(stone);
    }

    [SubscribeLocalEvent]
    private void OnSpoke(Entity<InventoryComponent> ent, ref EntitySpokeEvent args)
    {
        if (args.Channel is not { } channel)
            return;

        var toParty = channel.ID == PartyChannel;
        if (!toParty && channel.ID != SharedChatSystem.CommonChannel || !TryGetStone(ent, out _))
            return;

        args.Channel = null; // Nothing else may send it again.
        if (toParty && _party.PartyOf(ent).Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-sending-stone-no-party"), ent, ent);
            return;
        }

        Send(ent, args.Message, channel, toParty);
    }

    private void Send(EntityUid speaker, string message, RadioChannelPrototype channel, bool toParty)
    {
        var nameEv = new TransformSpeakerNameEvent(speaker, Name(speaker));
        RaiseLocalEvent(speaker, nameEv);

        var speech = nameEv.SpeechVerb != null && ProtoMan.Resolve(nameEv.SpeechVerb, out var changed)
            ? changed
            : _chat.GetSpeechVerb(speaker, message);
        var verb = Loc.GetString(_random.Pick(speech.SpeechVerbStrings));

        var understood = Line(message);
        ChatMessage? garbled = null;
        if (_languages.TryGetSpoken(speaker, out var language))
        {
            garbled = Line(CFLanguageRules.Garble(language.Syllables, message));
            if (language.ID != CFLanguageRules.DefaultLanguage)
            {
                understood = Line(Loc.GetString("cf-language-tag",
                    ("language", Loc.GetString(language.Name)), ("message", message)));
            }
        }

        var listeners = EntityQueryEnumerator<ActorComponent>();
        while (listeners.MoveNext(out var listener, out var actor))
        {
            if (!Hears(speaker, listener, toParty))
                continue;

            var foreign = garbled != null && listener != speaker && !_languages.Understands(listener, language!.ID);
            _net.ServerSendMessage(new MsgChatMessage { Message = foreign ? garbled! : understood },
                actor.PlayerSession.Channel);
        }

        _replay.RecordServerMessage(understood);
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Sending stone message from {ToPrettyString(speaker):user} on {channel.LocalizedName}: {message}");

        ChatMessage Line(string words)
        {
            var wrapped = Loc.GetString(speech.Bold ? "chat-radio-message-wrap-bold" : "chat-radio-message-wrap",
                ("color", channel.Color),
                ("fontType", speech.FontId),
                ("fontSize", speech.FontSize),
                ("verb", verb),
                ("channel", $"\\[{channel.LocalizedName}\\]"),
                ("name", FormattedMessage.EscapeText(nameEv.VoiceName)),
                ("message", FormattedMessage.EscapeText(words)));
            return new ChatMessage(ChatChannel.Radio, words, wrapped, NetEntity.Invalid, null);
        }
    }

    /// <summary>A stone's wearer, of the speaker's party on that channel, or a ghost that hears every radio channel.</summary>
    private bool Hears(EntityUid speaker, EntityUid listener, bool toParty)
    {
        if (TryComp(listener, out ActiveRadioComponent? radio) && radio.ReceiveAllChannels)
            return true;

        return TryGetStone(listener, out _) && (!toParty || _party.SameParty(speaker, listener));
    }
}
