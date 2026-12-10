using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Discord.DiscordLink;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Content.Shared.Database;
using NetCord;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Server.CF.DiscordRelay;

/// <summary>
/// Lets admins who are not in the game kick and ban from Discord, through stock's bot (<see cref="DiscordLink"/>):
/// <c>!players</c>, <c>!kick name reason</c> and <c>!ban name time reason</c>. A command only counts in the admin chat
/// channel (<c>admin.chat_discord_channel_id</c>) and from someone with the role in
/// <see cref="CFCVars.DiscordAdminRoleId"/>. With either unset, nothing here does anything.
/// </summary>
public sealed partial class CFDiscordAdminSystem : EntitySystem
{
    [Dependency] private DiscordLink _link = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IServerNetManager _net = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IChatManager _chat = default!;

    public override void Initialize()
    {
        base.Initialize();

        _link.OnCommandReceived += OnCommand;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _link.OnCommandReceived -= OnCommand;
    }

    // Called on the bot's thread: read the message here, and do everything else on the main thread.
    private void OnCommand(CommandReceivedEventArgs args)
    {
        var command = args.Command.ToLowerInvariant();
        if (command != "players" && command != "kick" && command != "ban")
            return;

        var message = args.Message;
        if (message.Author.IsBot)
            return;

        var channel = message.ChannelId;
        var author = message.Author.Username;
        var roles = message.Author is GuildUser member ? member.RoleIds.ToArray() : Array.Empty<ulong>();
        var arguments = args.Arguments;

        _tasks.RunOnMainThread(() => Run(command, arguments, channel, author, roles));
    }

    private void Run(string command, List<string> arguments, ulong channel, string author, ulong[] roles)
    {
        // Anywhere but the admin channel the command is ignored without a word, so the bot does not answer strangers.
        if (!ulong.TryParse(_cfg.GetCVar(CCVars.AdminChatDiscordChannelId), out var adminChannel) || channel != adminChannel)
            return;

        if (!ulong.TryParse(_cfg.GetCVar(CFCVars.DiscordAdminRoleId), out var role))
        {
            Reply(channel, Loc.GetString("cf-discord-admin-no-role-set"));
            return;
        }

        if (!roles.Contains(role))
        {
            Reply(channel, Loc.GetString("cf-discord-admin-not-allowed"));
            return;
        }

        switch (command)
        {
            case "players":
                Players(channel);
                break;
            case "kick":
                Kick(arguments, channel, author);
                break;
            case "ban":
                Ban(arguments, channel, author);
                break;
        }
    }

    private void Players(ulong channel)
    {
        var names = _player.Sessions.Select(s => s.Name).OrderBy(n => n).ToArray();
        Reply(channel, names.Length == 0
            ? Loc.GetString("cf-discord-admin-players-none")
            : Loc.GetString("cf-discord-admin-players", ("count", names.Length), ("names", string.Join(", ", names))));
    }

    private void Kick(List<string> arguments, ulong channel, string author)
    {
        if (arguments.Count < 1)
        {
            Reply(channel, Loc.GetString("cf-discord-admin-kick-usage", ("prefix", _link.BotPrefix)));
            return;
        }

        var name = arguments[0];
        if (!_player.TryGetSessionByUsername(name, out var session))
        {
            Reply(channel, Loc.GetString("cf-discord-admin-not-online", ("name", name)));
            return;
        }

        var reason = CFDiscordAdminCommands.Reason(arguments, 1) ?? Loc.GetString("cf-discord-admin-no-reason");
        _net.DisconnectChannel(session.Channel, Loc.GetString("cf-discord-admin-kick-message", ("reason", reason)));

        var done = Loc.GetString("cf-discord-admin-kicked", ("name", session.Name), ("admin", author), ("reason", reason));
        Log.Info(done);
        _chat.SendAdminAlert(done);
        Reply(channel, done);
    }

    private async void Ban(List<string> arguments, ulong channel, string author)
    {
        try
        {
            if (arguments.Count < 2 || !CFDiscordAdminCommands.TryParseMinutes(arguments[1], out var minutes))
            {
                Reply(channel, Loc.GetString("cf-discord-admin-ban-usage", ("prefix", _link.BotPrefix)));
                return;
            }

            var name = arguments[0];
            var located = await _locator.LookupIdByNameOrIdAsync(name);
            if (located == null)
            {
                Reply(channel, Loc.GetString("cf-discord-admin-unknown-player", ("name", name)));
                return;
            }

            if (!Enum.TryParse(_cfg.GetCVar(CCVars.ServerBanDefaultSeverity), true, out NoteSeverity severity))
                severity = NoteSeverity.High;

            var reason = CFDiscordAdminCommands.Reason(arguments, 2) ?? Loc.GetString("cf-discord-admin-no-reason");

            // As the ban console command does. Anyone it matches who is online is kicked by the ban manager.
            var info = new CreateServerBanInfo(reason);
            info.AddUser(located.UserId, located.Username);
            info.AddHWId(located.LastHWId);
            if (minutes > 0)
                info.WithMinutes(minutes);
            info.WithSeverity(severity);
            _bans.CreateServerBan(info);

            var done = minutes > 0
                ? Loc.GetString("cf-discord-admin-banned", ("name", located.Username), ("admin", author), ("minutes", minutes), ("reason", reason))
                : Loc.GetString("cf-discord-admin-banned-forever", ("name", located.Username), ("admin", author), ("reason", reason));
            Log.Info(done);
            _chat.SendAdminAlert(done);
            Reply(channel, done);
        }
        catch (Exception e)
        {
            Log.Error($"Error while banning from Discord:\n{e}");
            Reply(channel, Loc.GetString("cf-discord-admin-error"));
        }
    }

    private async void Reply(ulong channel, string text)
    {
        try
        {
            await _link.SendMessageAsync(channel, text);
        }
        catch (Exception e)
        {
            Log.Error($"Error while answering a Discord command:\n{e}");
        }
    }
}
