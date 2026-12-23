using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFBladeBrakeSystem))]
public sealed class CFBladeBrakeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBladeBrakeFighter
  components:
  - type: CFCombatant
    level: 2
    currentHp: 100
    maxHp: 100
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 50
";

    private CFDevMap _map = default!;

    private EntityUid Fighter(int x, bool brake = true)
    {
        var uid = SEntMan.SpawnAttachedTo("CFBladeBrakeFighter", _map.Local(x, 0));
        if (brake)
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(uid,
                Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFBladeBrake")));
        return uid;
    }

    private EntityUid Hold(EntityUid uid, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(uid, item, animate: false));
        return item;
    }

    [Test]
    public async Task StoppedShoveSpendsOneReactionAndLeavesNoFollowUp()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var origin = Fighter(0, false);
            var target = Fighter(1);
            Hold(target, "CFLongsword");
            SEntMan.GetComponent<CFCombatOptionsComponent>(origin).PowerfulShove = true;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(target);
            Assert.That(options.BladeBrake);
            var maneuver = SEntMan.System<CFManeuverSystem>().TryManeuver(origin, target, () => { });
            Assert.That(maneuver, Is.EqualTo(CFManeuver.Shove));
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
            Assert.That(SEntMan.HasComponent<CFShoveStrideComponent>(origin), Is.False);
            Assert.That(SEntMan.HasComponent<CFShoveImpactComponent>(target), Is.False);
            var body = SEntMan.GetComponent<PhysicsComponent>(target);
            Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero));
            Assert.That(SEntMan.System<CFConditionSystem>().Push(origin, target, 10), Is.EqualTo(10));
            Assert.That(body.LinearVelocity.Length(), Is.EqualTo(12f).Within(0.01f));
        });
    }

    [TestCase(15, true, 0)]
    [TestCase(20, false, 5)]
    [TestCase(30, true, 5)]
    public async Task PushAndPullRespectTheTwentyFootBoundary(int feet, bool pull, int allowed)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-3, -1, 4, 2), avoidStructures: true);
        var target = EntityUid.Invalid;
        var start = Vector2.Zero;
        var away = Vector2.Zero;
        await Server.WaitAssertion(() =>
        {
            var origin = Fighter(-2, false);
            target = Fighter(0);
            Hold(target, "CFLongsword");
            var transform = SEntMan.System<SharedTransformSystem>();
            start = transform.GetWorldPosition(target);
            away = start - transform.GetWorldPosition(origin);
            Assert.That(SEntMan.System<CFConditionSystem>().Push(origin, target, feet, pull), Is.EqualTo(allowed));
            var body = SEntMan.GetComponent<PhysicsComponent>(target);
            Assert.That(body.LinearVelocity.Length(), Is.EqualTo(allowed * 6f / CFMelee.FeetPerTile).Within(0.01f));
            Assert.That(SEntMan.HasComponent<CFBrakedPushComponent>(target), Is.EqualTo(allowed > 0));
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            var delta = SEntMan.System<SharedTransformSystem>().GetWorldPosition(target) - start;
            Assert.That(delta.Length(), Is.LessThanOrEqualTo(allowed / CFMelee.FeetPerTile + 0.05f));
            if (allowed > 0)
                Assert.That(Vector2.Dot(delta, pull ? -away : away), Is.Positive);
        });
    }

    [Test]
    public async Task RequiresUsableReactionAndWieldedMeleeWeapon()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var brake = SEntMan.System<CFBladeBrakeSystem>();
            var target = Fighter(0);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(target);
            Assert.That(brake.Limit(target, 5), Is.EqualTo(5));
            var sword = Hold(target, "CFGreatsword");
            Assert.That(brake.Limit(target, 5), Is.EqualTo(5));
            var wield = SEntMan.GetComponent<WieldableComponent>(sword);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield((sword, wield), target));
            options.NoReactions = true;
            Assert.That(brake.Limit(target, 5), Is.EqualTo(5));
            options.NoReactions = false;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(target, CFConditionKind.Restrained, 1, 60f, target, 0);
            Assert.That(brake.Limit(target, 5), Is.EqualTo(5));
            conditions.EndCondition(target, CFConditionKind.Restrained);
            Assert.That(brake.Limit(target, 0), Is.Zero);
            Assert.That(options.ReactionSpent, Is.Zero);
            Assert.That(brake.Limit(target, 5), Is.Zero);
            var archer = Fighter(2);
            Hold(archer, "CFShortbow");
            Assert.That(brake.Limit(archer, 5), Is.EqualTo(5));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(archer).ReactionSpent, Is.Zero);
            var plain = Fighter(3, false);
            Hold(plain, "CFLongsword");
            Assert.That(brake.Limit(plain, 5), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task OpenWaterNeedsASolidAnchorWithinReach()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                SEntMan.SpawnAttachedTo("CFWaterRough", _map.Local(x, y));
            var target = Fighter(0);
            Hold(target, "CFLongsword");
            var brake = SEntMan.System<CFBladeBrakeSystem>();
            Assert.That(brake.Limit(target, 5), Is.EqualTo(5));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(target).ReactionSpent, Is.Zero);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(target, _map.Local(1, 0));
            Assert.That(brake.Limit(target, 5), Is.Zero);
        });
    }

    [Test]
    public async Task RepositionConsumesTheReactionOnlyForAnActualMove()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var origin = Fighter(0, false);
            var target = Fighter(1);
            Hold(target, "CFLongsword");
            SEntMan.System<CFConditionSystem>().ApplyGrabbed(target, origin, 6f);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(target);
            var reposition = SEntMan.System<CFRepositionSystem>();
            var destination = _map.Local(1, 0);
            Assert.That(reposition.TryLimit(origin, target, ref destination));
            Assert.That(options.ReactionSpent, Is.Zero);
            destination = _map.Local(2, 0);
            // Grabbed requires a manipulate flat check. Even a disrupted attempt spends the reaction.
            reposition.TryLimit(origin, target, ref destination);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
        });
    }
}
