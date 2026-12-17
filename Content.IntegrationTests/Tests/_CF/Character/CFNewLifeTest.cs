using Content.Client.CF.Respawn;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Respawn;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A new ghost waits a minute before it may respawn, and agrees to the New Life rule first.</summary>
[TestFixture]
[TestOf(typeof(CFRespawnTimerSystem))]
public sealed class CFNewLifeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 1, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task ANewGhostWaitsAMinute()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ghost = default;

        await Server.WaitAssertion(() =>
        {
            var timers = SEntMan.System<CFRespawnTimerSystem>();
            ghost = SEntMan.SpawnAttachedTo("MobObserver", map.Local(0, 0));

            Assert.That(timers.Remaining(ghost).TotalSeconds, Is.EqualTo(60).Within(1), "A new ghost waits a minute.");
            Assert.That(timers.Remaining(null), Is.EqualTo(System.TimeSpan.Zero), "Nobody else waits.");
        });

        await Pair.RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var timers = SEntMan.System<CFRespawnTimerSystem>();
            Assert.That(timers.Remaining(ghost).TotalSeconds, Is.EqualTo(55).Within(1.5), "The wait counts down.");

            SEntMan.GetComponent<CFRespawnTimerComponent>(ghost).ReadyAt = System.TimeSpan.Zero;
            Assert.That(timers.Remaining(ghost), Is.EqualTo(System.TimeSpan.Zero), "And ends.");
        });
    }

    [Test]
    public async Task AgreeNeedsThePhrase()
    {
        await Client.WaitAssertion(() =>
        {
            var agreed = 0;
            var window = new CFNewLifeWindow();
            window.Agreed += _ => agreed++;

            Assert.That(window.AgreeButton.Disabled, "Agree is closed until the phrase is typed.");
            Assert.That(window.TryAgree(), Is.False);

            window.Phrase.Text = "new life";
            Assert.That(window.TryAgree(), Is.False, "Other words do not agree.");
            Assert.That(agreed, Is.Zero);

            window.Phrase.Text = " newliferule ";
            Assert.That(window.TryAgree(), "The phrase agrees, whatever its case.");
            Assert.That(agreed, Is.EqualTo(1));

            Assert.Multiple(() =>
            {
                Assert.That(CFRespawnTimerSystem.Agrees(CFRespawnTimerSystem.Phrase));
                Assert.That(CFRespawnTimerSystem.Agrees(""), Is.False);
                Assert.That(CFRespawnTimerSystem.Agrees(null), Is.False);
            });
        });
    }
}
