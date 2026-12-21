using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Classes;

[TestFixture]
[TestOf(typeof(CFLanternSystem))]
public sealed class CFLanternTest : GameTest
{
    private static readonly ProtoId<CFClassPrototype> ThaumaturgeId = "Thaumaturge";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task HeldLanternRevealsWithoutDestroyingInvisibilityOrHide()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 9, 2), avoidStructures: true);
        EntityUid hero = default, near = default, far = default, lamp = default;
        NetEntity net = default;
        var hands = SEntMan.System<SharedHandsSystem>();
        var lights = SEntMan.System<SharedPointLightSystem>();
        var conditions = SEntMan.System<CFConditionSystem>();
        var detection = SEntMan.System<CFStealthSystem>();
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(hero);
            xp.OptionPicks.Add(new CFOptionPick { Source = "class:Thaumaturge:Implement Adept", Value = "pick:AdeptLantern" });
            near = SEntMan.SpawnAttachedTo("MobHuman", map.Local(5, 0));
            far = SEntMan.SpawnAttachedTo("MobHuman", map.Local(8, 0));
            net = SEntMan.GetNetEntity(near);
            foreach (var target in new[] { near, far })
            {
                conditions.ApplyConcealed(target, CFConditionSystem.HiddenFlatCheck, true, 60f);
                var state = SEntMan.GetComponent<CFStealthComponent>(target);
                state.Active = true;
                state.Detection[hero] = CFDetection.Undetected;
                SEntMan.Dirty(target, state);
            }
            lamp = SEntMan.SpawnAttachedTo("CFImplementLantern", map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(hero, lamp));
        });

        async Task Check(bool lit)
        {
            await Pair.RunTicksSync(36);
            await Server.WaitAssertion(() =>
            {
                Assert.That(lights.EnsureLight(lamp).Radius, Is.EqualTo(lit ? 6f : 4f));
                var cond = SEntMan.GetComponent<CFConditionComponent>(near);
                Assert.That(cond.FlatCheckDc, Is.EqualTo(11));
                Assert.That(conditions.ConcealmentDc(near, cond), Is.EqualTo(lit ? 5 : 11));
                Assert.That(detection.Detection(near, hero), Is.EqualTo(lit ? CFDetection.Observed : CFDetection.Undetected));
                Assert.That(detection.Detection(far, hero), Is.EqualTo(CFDetection.Undetected));
            });
            await Client.WaitAssertion(() =>
            {
                CEntMan.FrameUpdate(1f / 60f);
                var state = CEntMan.GetComponent<CFStealthComponent>(CEntMan.GetEntity(net));
                Assert.That(state.LanternLit, Is.EqualTo(lit));
                Assert.That(state.ClientAlpha, Is.EqualTo(lit ? 0.55f : 0f));
            });
        }

        await Check(false);
        await Server.WaitPost(() =>
        {
            var cls = Server.ProtoMan.Index(ThaumaturgeId);
            var feature = cls.Features.Single(f => f.Name == "Implement Adept");
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feature.Grants, "class:Thaumaturge:7:Implement Adept");
        });
        await Check(true);
        await Server.WaitAssertion(() => Assert.That(hands.TryDrop(hero, lamp, checkActionBlocker: false)));
        await Check(false);
        await Server.WaitAssertion(() => Assert.That(hands.TryPickupAnyHand(hero, lamp)));
        await Check(true);
    }
}
