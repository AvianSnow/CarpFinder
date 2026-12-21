using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.Administration.Managers;
using Content.Server.CF.Respawn;
using Content.Server.CF.Upkeep;
using Content.Shared.CF.Respawn;
using Robust.Server.Console;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The respawn command is for moderators. A player goes back to the lobby from the ghost's Respawn button, once the
/// wait is over and the New Life phrase is typed.
/// </summary>
[TestFixture]
[TestOf(typeof(CFRespawnSystem))]
public sealed class CFRespawnTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 1, 1);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task OnlyAWaitedGhostWhoAgreesMayRespawn()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var session = Pair.Player!;
        var admins = Server.ResolveDependency<IAdminManager>();
        var groups = Server.ResolveDependency<IConGroupController>();

        await Server.WaitAssertion(() =>
        {
            var respawn = SEntMan.System<CFRespawnSystem>();

            admins.DeAdmin(session);
            Assert.That(admins.IsAdmin(session), Is.False);
            Assert.That(groups.CanCommand(session, "respawn"), Is.False, "The command is for moderators.");

            var living = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(session, living);
            Assert.That(respawn.CanRespawn(session, CFRespawnTimerSystem.Phrase), Is.False, "The living do not respawn.");

            var ghost = SEntMan.SpawnAttachedTo("MobObserver", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(session, ghost);
            Assert.That(respawn.CanRespawn(session, CFRespawnTimerSystem.Phrase), Is.False, "A new ghost waits.");

            SEntMan.GetComponent<CFRespawnTimerComponent>(ghost).ReadyAt = System.TimeSpan.Zero;
            Assert.That(respawn.CanRespawn(session, "let me out"), Is.False, "The phrase is checked on the server too.");
            Assert.That(respawn.CanRespawn(session, CFRespawnTimerSystem.Phrase), "Then it may.");
        });
    }
}
