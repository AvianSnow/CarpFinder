using Content.Server.Discord;
using Content.Shared.CF;
using Content.Shared.Chat;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CF.DiscordRelay;

/// <summary>
/// Tells a Discord channel that the server is up, who joins and leaves, and what players' characters say, through
/// the webhook in <see cref="CFCVars.DiscordChatWebhook"/>. Round start and end are stock's, on <c>discord.round_update_webhook</c>.
/// Whispers, emotes and OOC are not sent. Lines are sent a few at a time, because Discord limits a webhook to about
/// 30 messages a minute.
/// </summary>
public sealed partial class CFDiscordRelaySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DiscordWebhook _discord = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    /// <summary>How long lines are gathered before they are sent as one message.</summary>
    private static readonly TimeSpan SendEvery = TimeSpan.FromSeconds(2);

    /// <summary>Lines kept while Discord cannot be reached. Older ones are dropped past this.</summary>
    private const int MaxPending = 200;

    // Not game state: lines waiting to leave, lost with the process.
    private readonly List<string> _pending = new();
    private WebhookIdentifier? _webhook;
    private TimeSpan _nextSend;
    private bool _sending;
    private bool _announced;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, CFCVars.DiscordChatWebhook, OnWebhookChanged, true);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (_webhook == null)
            return;

        string text;
        if (args.NewStatus == SessionStatus.Connected)
            text = Loc.GetString("cf-discord-player-joined");
        else if (args.NewStatus == SessionStatus.Disconnected && args.OldStatus is SessionStatus.Connected or SessionStatus.InGame)
            text = Loc.GetString("cf-discord-player-left");
        else
            return;

        Queue(CFDiscordRelayFormat.Line(args.Session.Name, text));

        // Sent at once, not from Update: the server is paused before the first player and after the last.
        Flush();
    }

    private void Queue(string line)
    {
        if (_pending.Count >= MaxPending)
            _pending.RemoveAt(0);

        _pending.Add(line);
    }

    private void Flush()
    {
        if (_sending || _pending.Count == 0 || _webhook is not { } webhook)
            return;

        _nextSend = _timing.RealTime + SendEvery;
        Send(webhook, CFDiscordRelayFormat.TakeMessage(_pending));
    }

    private void OnWebhookChanged(string url)
    {
        _webhook = null;

        if (string.IsNullOrWhiteSpace(url))
            return;

        _discord.GetWebhook(url, data =>
        {
            _webhook = data.ToIdentifier();
            Log.Info($"Relaying chat to the Discord webhook \"{data.Name}\" in channel {data.ChannelId}.");

            if (_announced)
                return;

            // Sent at once, not from Update: an empty server is paused and does not tick.
            _announced = true;
            Send(data.ToIdentifier(), Loc.GetString("cf-discord-server-up"));
        });
    }

    [SubscribeLocalEvent]
    private void OnSpoke(EntitySpokeEvent args)
    {
        // A whisper is not for everyone, and only a player's character is relayed.
        if (_webhook == null || args.ObfuscatedMessage != null || !HasComp<ActorComponent>(args.Source))
            return;

        Queue(CFDiscordRelayFormat.Line(Name(args.Source), args.Message));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.RealTime < _nextSend)
            return;

        Flush();
    }

    private async void Send(WebhookIdentifier webhook, string content)
    {
        _sending = true;

        try
        {
            var response = await _discord.CreateMessage(webhook, new WebhookPayload { Content = content });
            Log.Debug($"Sent {content.Length} characters to Discord: {(int) response.StatusCode}.");
        }
        catch (Exception e)
        {
            Log.Error($"Error while relaying chat to Discord:\n{e}");
        }
        finally
        {
            _sending = false;

            // With nobody on, Update will not run to send what came in meanwhile, such as the last player leaving.
            if (_player.PlayerCount == 0)
                Flush();
        }
    }
}
