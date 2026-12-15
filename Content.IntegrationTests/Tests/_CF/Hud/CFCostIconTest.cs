using System;
using Content.Client.CF.Hud;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.CF.Hud;

/// <summary>The cost icon the HUD draws over an action: one, two or three actions, one to three, free, or none.</summary>
[TestFixture]
[TestOf(typeof(CFActionOverlay))]
public sealed class CFCostIconTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    [TestCase("CFShield", CFCostIcon.One, TestName = "A one action cantrip")]
    [TestCase("CFFireball", CFCostIcon.Two, TestName = "A two action spell")]
    [TestCase("CFHeal", CFCostIcon.Variable, TestName = "Heal is cast with one to three actions")]
    [TestCase("CFForceBarrage", CFCostIcon.Variable, TestName = "Force Barrage costs an action a bolt")]
    [TestCase("CFPrestidigitation", CFCostIcon.Two, TestName = "Modes that all cost the same are not variable")]
    [TestCase("CFActSuddenCharge", CFCostIcon.Two, TestName = "A two action activity")]
    [TestCase("CFActRage", CFCostIcon.One, TestName = "A one action activity")]
    [TestCase("CFActGrapple", CFCostIcon.One, TestName = "A basic action pays in its own system and still shows its cost")]
    [TestCase("CFActUnleashPsyche", CFCostIcon.Free, TestName = "A free action")]
    [TestCase("CFActReload", CFCostIcon.One, TestName = "Reload costs the weapon's reload in actions")]
    [TestCase("CFActRefocus", CFCostIcon.None, TestName = "Refocus takes a minute, not actions")]
    [TestCase("ActionSleep", CFCostIcon.None, TestName = "A stock action has no cost icon")]
    public async Task AnActionShowsWhatItCosts(string prototype, CFCostIcon expected)
    {
        await Server.WaitAssertion(() =>
        {
            var action = SEntMan.Spawn(prototype, MapCoordinates.Nullspace);
            Assert.That(SEntMan.System<CFActionPoolSystem>().CostIcon(action), Is.EqualTo(expected));
            SEntMan.DeleteEntity(action);
        });
    }

    [Test]
    public async Task EveryCostHasItsIcon()
    {
        var resources = Server.ResolveDependency<IResourceManager>();
        await Server.WaitAssertion(() =>
        {
            foreach (var cost in Enum.GetValues<CFCostIcon>())
            {
                if (CFActionOverlay.CostState(cost) is not { } state)
                {
                    Assert.That(cost, Is.EqualTo(CFCostIcon.Auto).Or.EqualTo(CFCostIcon.None), $"{cost} has no icon.");
                    continue;
                }

                Assert.That(resources.ContentFileExists($"/Textures/_CF/Actions/Icons.rsi/{state}.png"), $"The icon for {cost} exists.");
            }
        });
    }
}
