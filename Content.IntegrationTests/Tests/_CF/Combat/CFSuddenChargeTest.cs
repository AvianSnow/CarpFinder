using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFActivitySystem))]
public sealed class CFSuddenChargeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFChargeTestHero
  components:
  - type: CFCombatant
    level: 1
    speedFeet: 10
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 40
  - type: CFCombatOptions
  - type: CFActionPool
    npcRegenSeconds: 60
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFChargeTestHero
  id: CFChargeTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFActionPoolComponent Pool(EntityUid user) => SEntMan.GetComponent<CFActionPoolComponent>(user);
    private int Hp(EntityUid user) => SEntMan.GetComponent<CFCombatantComponent>(user).CurrentHp;
    private Vector2 Position(EntityUid user) => SEntMan.System<SharedTransformSystem>().GetMapCoordinates(user).Position;

    private string ChargeState(EntityUid user, EntityUid target)
    {
        var distance = Vector2.Distance(Position(user), Position(target));
        return SEntMan.TryGetComponent(user, out CFSuddenChargeComponent? charge)
            ? $"Gap {distance} tiles, {charge.StridesLeft} strides remaining at {charge.TilesPerStride} tiles."
            : $"Charge stopped {distance} tiles from the target.";
    }

    private (EntityUid, EntityUid, Entity<ActionComponent>) SetupCharge(string feat, int distance, string actionId = "CFActSuddenCharge")
    {
        var user = SEntMan.SpawnAttachedTo("CFChargeTestHero", _map.Local(0, 0));
        var target = SEntMan.SpawnAttachedTo("CFChargeTestEnemy", _map.Local(distance, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>(feat));
        var action = Actions.GetActions(user)
            .Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == actionId);
        return (user, target, action);
    }

    private bool CanStart(EntityUid user, EntityUid target, Entity<ActionComponent> action)
    {
        var attempt = new ActionAttemptEvent(user, target);
        SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref attempt);
        return !attempt.Cancelled;
    }

    [TestCase("CFBarrelingChargeFighter", true)]
    [TestCase("CFBarrelingChargeBarbarian", false)]
    public async Task BarrelingChargeNeedsTrainingAndChecksEachEnemyAlongOneStride(string feat, bool passes)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default, blocker = default;
        Vector2 start = default;
        await Server.WaitAssertion(() =>
        {
            Entity<ActionComponent> action;
            (user, target, action) = SetupCharge(feat, 3, "CFActBarrelingCharge");
            start = Position(user);
            Assert.That(CanStart(user, target, action), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Athletics");
            var far = SEntMan.SpawnAttachedTo("CFChargeTestEnemy", _map.Local(4, 0));
            Assert.That(CanStart(user, far, action), Is.False);
            blocker = SEntMan.SpawnAttachedTo("CFChargeTestEnemy", _map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(blocker).PrintedFortitude = passes ? -1000 : 1000;
            Assert.That(CanStart(user, target, action), Is.True);
            var paid = Pool(user).Stamina - 2 * Pool(user).StaminaPerAction;
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(Pool(user).Stamina, Is.EqualTo(paid).Within(0.01));
            Assert.That(Pool(user).Flourished, Is.True);
            Assert.That(Hp(target), Is.EqualTo(5000));
        });
        await Pair.RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.False, ChargeState(user, target));
            Assert.That(Hp(blocker), Is.EqualTo(5000));
            Assert.That(Pool(user).MapAttacks, Is.EqualTo(passes ? 1 : 0));
            Assert.That(Hp(target) < 5000, Is.EqualTo(passes));
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(user, target), Is.EqualTo(passes));
            if (!passes)
                Assert.That(Vector2.Distance(start, Position(user)), Is.InRange(0.01f, 0.7f));
        });
    }

    [TestCase("CFSuddenChargeFighter")]
    [TestCase("CFSuddenChargeBarbarian")]
    public async Task TwoStridesPayOnceAndStrikeOnlyAfterArrival(string feat)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default;
        Vector2 start = default;
        float paid = 0;
        await Server.WaitAssertion(() =>
        {
            Entity<ActionComponent> action;
            (user, target, action) = SetupCharge(feat, 5);
            start = Position(user);
            var pool = Pool(user);
            pool.MapAttacks = 1;
            paid = pool.Stamina - 2 * pool.StaminaPerAction;
            Assert.That(CanStart(user, target, action), Is.True);
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.True);
            Assert.That(pool.Stamina, Is.EqualTo(paid).Within(0.01));
            Assert.That(pool.Flourished, Is.True);
            Assert.That(CanStart(user, target, action), Is.False);
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(Hp(target), Is.EqualTo(5000));
        });
        await Pair.RunSeconds(0.15f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(start, Position(user)), Is.Positive);
            Assert.That(Hp(target), Is.EqualTo(5000));
        });
        // Tile friction affects arrival time. Allow time to cover both Strides
        // while staying well inside the six-second timeout and NPC recharge.
        await Pair.RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.False, ChargeState(user, target));
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(user, target), Is.True);
            Assert.That(Vector2.Distance(start, Position(user)), Is.InRange(3.7f, 4.01f));
            Assert.That(Hp(target), Is.LessThan(5000));
            Assert.That(Pool(user).Stamina, Is.EqualTo(paid).Within(0.01));
            Assert.That(Pool(user).MapAttacks, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task RangeDependsOnSpeedAndTheHeldWeapon()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default;
        await Server.WaitAssertion(() =>
        {
            Entity<ActionComponent> action;
            (user, target, action) = SetupCharge("CFSuddenChargeFighter", 6);
            Assert.That(CanStart(user, target, action), Is.False);
            var spear = SEntMan.SpawnAttachedTo("CFLongspear", _map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, spear), Is.True);
            var wield = SEntMan.GetComponent<WieldableComponent>(spear);
            Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((spear, wield), user), Is.True);
            Pool(user).Stamina = CFActionPoolSystem.MaxStamina(Pool(user));
            Assert.That(CanStart(user, target, action), Is.True);
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
        });
        await Pair.RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            var sizes = SEntMan.System<CFSizeSystem>();
            Assert.That(sizes.InReach(user, target, 10), Is.True, ChargeState(user, target));
            Assert.That(sizes.InReach(user, target, 5), Is.False);
            Assert.That(Hp(target), Is.LessThan(5000));
        });
    }

    [Test]
    public async Task BlockedLaneOrMissingActionsDoesNotPayOrStrike()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var (user, target, action) = SetupCharge("CFSuddenChargeFighter", 4);
            var pool = Pool(user);
            var before = pool.Stamina;
            pool.Stamina = pool.StaminaPerAction;
            Assert.That(CanStart(user, target, action), Is.False);
            pool.Stamina = before;
            Assert.That(CanStart(user, target, action), Is.True);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(2, 0));
            Assert.That(CanStart(user, target, action), Is.False);
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(before));
            Assert.That(pool.Flourished, Is.False);
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(Hp(target), Is.EqualTo(5000));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task InterruptedChargeDoesNotDeliverADistantStrike(bool wall)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, target = default;
        await Server.WaitAssertion(() =>
        {
            Entity<ActionComponent> action;
            (user, target, action) = SetupCharge("CFSuddenChargeFighter", 5);
            Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = target });
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.True);
        });
        await Pair.RunSeconds(0.12f);
        await Server.WaitAssertion(() =>
        {
            if (wall)
                SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(3, 0));
            else
            {
                // A grab breaks automatically when its source is out of melee reach.
                var grabber = SEntMan.SpawnAttachedTo("CFChargeTestEnemy", SEntMan.GetComponent<TransformComponent>(user).Coordinates);
                SEntMan.System<CFConditionSystem>().ApplyGrabbed(user, grabber);
                // Automatic NPC Escape is itself an attack. Isolate the charge's attack count.
                SEntMan.GetComponent<CFConditionComponent>(user).NextEscape = System.TimeSpan.MaxValue;
            }
        });
        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFSuddenChargeComponent>(user), Is.False);
            Assert.That(SEntMan.System<CFSizeSystem>().InReach(user, target), Is.False);
            Assert.That(Pool(user).MapAttacks, Is.Zero);
            Assert.That(Pool(user).Flourished, Is.True);
            Assert.That(Hp(target), Is.EqualTo(5000));
        });
    }
}
