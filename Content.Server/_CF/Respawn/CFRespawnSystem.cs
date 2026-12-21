using Content.Server.CF.Upkeep;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Shared.CF.Respawn;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Robust.Shared.Player;

namespace Content.Server.CF.Respawn;

/// <summary>
/// Sends a ghost back to the lobby for a new character, from the ghost's Respawn button. The respawn command is for
/// moderators only, so this is the one way a player has.
/// </summary>
public sealed partial class CFRespawnSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private CFPlayerBodySystem _bodies = default!;
    [Dependency] private CFRespawnTimerSystem _timers = default!;

    [SubscribeNetworkEvent]
    private void OnRequest(CFRespawnRequestEvent ev, EntitySessionEventArgs args)
    {
        if (CanRespawn(args.SenderSession, ev.Phrase))
            Respawn(args.SenderSession);
    }

    /// <summary>Only a ghost whose wait is over, and who typed the phrase, may respawn itself.</summary>
    public bool CanRespawn(ICommonSession session, string? phrase)
    {
        return CFRespawnTimerSystem.Agrees(phrase)
               && HasComp<GhostComponent>(session.AttachedEntity)
               && _timers.Remaining(session.AttachedEntity) <= TimeSpan.Zero;
    }

    /// <summary>Back to the lobby. The old body drops what it carried and goes, which gives its job slot back.</summary>
    public void Respawn(ICommonSession session)
    {
        _mind.TryGetMind(session, out var mind, out _);
        var body = CompOrNull<MindComponent>(mind)?.OwnedEntity;

        _ticker.Respawn(session);

        // The mind may have left the body for good, as a ghost who cannot return, so bodies are also found by player.
        if (body != null && HasComp<CFPlayerBodyComponent>(body))
            _bodies.ReleaseBody(body.Value);

        _bodies.ReleaseBodiesOf(session.UserId);
    }
}
