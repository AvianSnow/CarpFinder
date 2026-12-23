using System.Linq;
using System.Numerics;
using Content.Server.CF.Actions;
using Content.Shared.CF.Effects;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFSleekRepositionSystem))]
public sealed class CFFlurryRepositionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFlurryRepositionTestHero
  components:
  - type: CFCombatant
    level: 4
    armorClass: 1
    maxHp: 5000
    currentHp: 5000
  - type: CFAbilityScore
    abilityModifiers:
      Strength: 60
      Dexterity: 40
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFFlurryRepositionTestHero
  id: CFFlurryRepositionTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private CFActionPoolComponent Pool(EntityUid user) => SEntMan.GetComponent<CFActionPoolComponent>(user);

    private EntityUid Actor(int x)
    {
        var user = SEntMan.SpawnAttachedTo(x == 0 ? "CFFlurryRepositionTestHero" : "CFFlurryRepositionTestEnemy", _map.Local(x, 0));
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        return user;
    }

    private EntityUid Hold(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(user).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(user, item, checkActionBlocker: false), Is.True);
        return item;
    }

    private Vector2 Position(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);

    private CFFlurryPlacementComponent Offer(EntityUid user) => SEntMan.GetComponent<CFFlurryPlacementComponent>(user);

    private (EntityUid User, EntityUid Foe) Open()
    {
        var user = Actor(0);
        var foe = Actor(1);
        SEntMan.GetComponent<CFCombatantComponent>(user).ProficiencyRanks["Athletics"] = CFProficiencyRank.Expert;
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        features.ApplyClassFeatures(user, Server.ProtoMan.Index<CFClassPrototype>("Monk"), 4);
        features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFFlurryofManeuvers"));
        var pool = Pool(user);
        pool.Stamina = CFActionPoolSystem.MaxStamina(pool);
        var before = pool.Stamina;
        Reposition(user, foe, "CFActFlurryManeuvers");
        Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction));
        Assert.That(pool.MapAttacks, Is.EqualTo(1));
        Assert.That(Offer(user).Target, Is.EqualTo(foe));
        return (user, foe);
    }

    private void Reposition(EntityUid user, EntityUid foe, string id)
    {
        var action = Actions.GetActions(user).Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id);
        SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = 3;
        Actions.PerformAction(user, action, new CFActivityTargetEvent { Target = foe });
    }

    private void Place(EntityUid user, int x, int y)
    {
        var action = Actions.GetActions(user).Single(a => SEntMan.HasComponent<CFFlurryDestinationComponent>(a));
        Actions.PerformAction(user, action, new CFFlurryDestinationEvent { Target = _map.Local(x, y) });
    }

    [Test]
    public async Task NaturalReachAndPathApplyEvenAfterStaminaRefills()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var (user, foe) = Open();
            var start = Position(foe);
            SEntMan.EventBus.RaiseLocalEvent(user, new CFTurnRefilledEvent());
            var stamina = Pool(user).Stamina;
            var attacks = Pool(user).MapAttacks;
            Place(user, 4, 0);
            Assert.That(Position(foe), Is.EqualTo(start), "Outside natural reach.");
            Place(user, -1, 0);
            Assert.That(Position(foe), Is.EqualTo(start), "Path crosses the monk.");
            Place(user, 0, 1);
            var end = Position(foe);
            Assert.That(Vector2.Distance(start, end), Is.InRange(0.99f, 1.42f));
            Assert.That(Offer(user).Feet, Is.Zero);
            Place(user, 1, 0);
            Assert.That(Position(foe), Is.EqualTo(end));
            Assert.That(Pool(user).Stamina, Is.EqualTo(stamina));
            Assert.That(Pool(user).MapAttacks, Is.EqualTo(attacks));
        });
    }

    [Test]
    public async Task SecondRepositionReplacesFirstAndKeepsOriginalSource()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var (user, foe) = Open();
            var previous = Offer(user);
            var stamina = Pool(user).Stamina;
            var start = Position(foe);
            Reposition(user, foe, "CFActFlurryFollowup");
            Assert.That(Offer(user).Action, Is.Not.EqualTo(previous.Action));
            Assert.That(Offer(user).Source, Is.EqualTo(previous.Source));
            Place(user, 0, 1);
            Assert.That(Position(foe), Is.Not.EqualTo(start));
            Assert.That(Pool(user).MapAttacks, Is.EqualTo(2));
            Assert.That(Pool(user).Stamina, Is.EqualTo(stamina));
        });
    }

    [Test]
    public async Task WallRefusesPlacementAndBladeBrakeConsumesValidPlacement()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var (user, foe) = Open();
            var start = Position(foe);
            var wall = SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(0, 1));
            Place(user, 0, 1);
            Assert.That(Position(foe), Is.EqualTo(start));
            Assert.That(Offer(user).Feet, Is.Positive);
            SEntMan.DeleteEntity(wall);
            Hold(foe, "CFLongsword");
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(foe);
            options.BladeBrake = true;
            Place(user, 0, 1);
            Assert.That(Position(foe), Is.EqualTo(start));
            Assert.That(Offer(user).Feet, Is.Zero);
            Assert.That(CFReactions.CanSpend(options, CFReactions.Granted), Is.False);
        });
    }

    [TestCase("expiry")]
    [TestCase("source")]
    [TestCase("movement")]
    public async Task StalePlacementIsRemoved(string reason)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            var pair = Open();
            user = pair.User;
            if (reason == "source")
                Actions.RemoveAction(Offer(user).Source);
            if (reason == "movement")
                SEntMan.System<SharedTransformSystem>().SetCoordinates(pair.Foe, _map.Local(3, 0));
        });
        await Pair.RunSeconds(reason == "expiry" ? 6.3f : 0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFFlurryPlacementComponent>(user), Is.False);
            Assert.That(Actions.GetActions(user).Any(a => SEntMan.HasComponent<CFFlurryDestinationComponent>(a)), Is.False);
        });
    }
}
