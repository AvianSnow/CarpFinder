using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Crafting;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.UserInterface;
using Content.Server.CF.Crafting;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Harvest;
using Content.Shared.CF.MonsterGear;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.MonsterGear;

/// <summary>Refining at the workbench: only with what lies on it, and the tab that asks for it.</summary>
[TestFixture]
[TestOf(typeof(CFWorkbenchSystem))]
public sealed class CFMonsterGearBenchTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);

    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T match)
                yield return match;
            foreach (var inner in Descendants<T>(child))
                yield return inner;
        }
    }

    [TestCase("CFWorkbench", true)]
    [TestCase("CFWorkbenchSewing", false)]
    public async Task ItUsesOnlyWhatLiesOnTheBench(string id, bool refines)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid bench = default, sword = default, near = default, far = default, away = default, smith = default;
        await Server.WaitPost(() =>
        {
            EntityUid Parts(int x)
            {
                var uid = SEntMan.SpawnAttachedTo("CFMonsterParts", map.Local(x, 0));
                var part = SEntMan.EnsureComponent<CFMonsterPartComponent>(uid);
                part.GearCopper = 2_000;
                part.Damage.Add("Fire");
                SEntMan.System<SharedPhysicsSystem>().WakeBody(uid);
                return uid;
            }

            bench = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
            sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(0, 0));
            away = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(3, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(sword);
            near = Parts(0);
            far = Parts(3);
            smith = SEntMan.SpawnAttachedTo("CFGearTestSmith", map.Local(2, 0));
        });
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFWorkbenchSystem>();
            var station = new Entity<CFWorkbenchComponent>(bench, SEntMan.GetComponent<CFWorkbenchComponent>(bench));
            var state = system.Gear(station, smith);
            Assert.That(state != null, Is.EqualTo(refines), "Only where runes are attached.");
            Assert.That(system.WorkGear(station, smith, away, CFGearJob.Refine), Is.False, "That sword is not on the bench.");
            Assert.That(system.WorkGear(station, smith, sword, CFGearJob.Refine), Is.EqualTo(refines));
            Assert.That(SEntMan.EntityExists(far) && !SEntMan.IsQueuedForDeletion(far));
            if (state == null)
                return;

            Assert.That(state.Items.Single().Gain, Is.EqualTo(2_000), "The far parts do not count.");
            Assert.That(SEntMan.IsQueuedForDeletion(near) || SEntMan.Deleted(near));
            Assert.That(SEntMan.System<CFMonsterGearSystem>().Level(sword), Is.EqualTo(1));
            Assert.That(system.WorkGear(station, smith, sword, CFGearJob.Refine), Is.False, "Parts are used once.");
        });
    }

    /// <summary>From the window's message to the finished work, and nothing happens before the time is up.</summary>
    [Test]
    public async Task TheWorkTakesFourSeconds()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid bench = default, sword = default, smith = default;
        await Server.WaitPost(() =>
        {
            bench = SEntMan.SpawnAttachedTo("CFWorkbench", map.Local(0, 0));
            sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(0, 0));
            var parts = SEntMan.SpawnAttachedTo("CFMonsterParts", map.Local(0, 0));
            SEntMan.EnsureComponent<CFMonsterPartComponent>(parts).GearCopper = 2_000;
            SEntMan.System<SharedPhysicsSystem>().WakeBody(sword);
            SEntMan.System<SharedPhysicsSystem>().WakeBody(parts);
            smith = SEntMan.SpawnAttachedTo("CFGearTestSmith", map.Local(1, 0));
        });
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() =>
        {
            var message = new CFWorkbenchGearMessage(SEntMan.GetNetEntity(sword), CFGearJob.Refine) { Actor = smith };
            SEntMan.EventBus.RaiseLocalEvent(bench, message);
        });

        int early = -1, late = -1;
        await Pair.RunSeconds(2);
        await Server.WaitPost(() => early = SEntMan.System<CFMonsterGearSystem>().Level(sword));
        await Pair.RunSeconds(3);
        await Server.WaitPost(() => late = SEntMan.System<CFMonsterGearSystem>().Level(sword));
        Assert.That((early, late), Is.EqualTo((0, 1)));
    }

    [Test]
    public async Task TheTabOffersWhatThePartsCanDo()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFWorkbenchWindow();
            CFWorkbenchState State(CFWorkbenchGearState gear) =>
                new(new List<CFWorkbenchEntry>(), new List<CFWorkbenchModularEntry>(), new List<NetEntity>(), gear);

            window.UpdateState(State(null));
            Assert.That(window.Gear.Parent, Is.Null, "No tab at a bench that does not refine.");

            var item = new NetEntity(4321);
            window.UpdateState(State(new CFWorkbenchGearState(new List<CFWorkbenchGearEntry>
            {
                new(item, CFGearKind.Weapon, null, 6_000, 1_000,
                    new List<CFImbuedPower> { new() { Power = "FireMight", Copper = 3_500 } },
                    new List<CFGearOffer> { new("FireMight", null, 1_200) }),
            }, 5, true)));
            Assert.That(window.Gear.Parent, Is.EqualTo(window.Tabs));

            var texts = Descendants<Button>(window.Gear).Select(b => b.Text).ToList();
            Assert.That(texts, Has.Some.Contains("Refine with 10 gp"));
            Assert.That(texts, Has.Some.Contains("Might of fire (12 gp)"));
            Assert.That(texts, Has.Some.EqualTo("Salvage for half"));

            window.UpdateState(State(new CFWorkbenchGearState(new List<CFWorkbenchGearEntry>
            {
                new(item, CFGearKind.Weapon, "cf-gear-blocked-runes", 0, 0, new List<CFImbuedPower>(), new List<CFGearOffer>()),
            }, 5, true)));
            Assert.That(Descendants<Button>(window.Gear).Count(), Is.EqualTo(1), "Only its name, and why not.");
        });
    }

    /// <summary>At the window's smallest size every button still ends inside it.</summary>
    [Test]
    public async Task TheTabFitsTheSmallestWindow()
    {
        CFWorkbenchWindow window = null!;
        await Client.WaitPost(() =>
        {
            window = new CFWorkbenchWindow();
            window.OpenCentered();
            window.SetSize = new Vector2(600, 400);
            window.UpdateState(new CFWorkbenchState(new List<CFWorkbenchEntry>(), new List<CFWorkbenchModularEntry>(), new List<NetEntity>(),
                new CFWorkbenchGearState(new List<CFWorkbenchGearEntry>
                {
                    new(new NetEntity(4321), CFGearKind.Weapon, null, 70_000, 1_000,
                        new List<CFImbuedPower> { new() { Power = "BaneTechnique", Against = "Aberration", Copper = 3_500 } },
                        new List<CFGearOffer> { new("BaneTechnique", "Aberration", 1_200) }),
                }, 2, false)));
            window.Tabs.CurrentTab = window.Tabs.ChildCount - 1;
        });
        await Pair.RunTicksSync(5);
        try
        {
            var outside = new List<string>();
            var laid = 0f;
            await Client.WaitPost(() =>
            {
                foreach (var button in Descendants<Button>(window.Gear))
                {
                    laid = float.Max(laid, button.Size.X);
                    if (button.GlobalPosition.X + button.Size.X > window.GlobalPosition.X + window.Size.X)
                        outside.Add(button.Text);
                }
            });
            Assert.That(laid, Is.GreaterThan(50), "The tab was laid out.");
            Assert.That(outside, Is.Empty);
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }
    }
}
