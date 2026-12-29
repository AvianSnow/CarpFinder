using Content.Shared.Verbs;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Character;
using Content.Shared.Actions.Components;
using Content.Shared.Actions;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>Mirror's Reflection: a second image of the Thaumaturge that is hurt as they are.</summary>
[TestFixture]
[TestOf(typeof(CFMirrorSystem))]
public sealed class CFMirrorTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFMirrorTestHero
  components:
  - type: CFCombatant
    level: 7
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFMirrorTestHero
  id: CFMirrorTestFoe
  components:
  - type: CFFaction
    faction: Monster
";

    private CFDevMap _map = default!;

    private CFMirrorSystem Mirror => SEntMan.System<CFMirrorSystem>();

    private CFEffectSystem Effects => SEntMan.System<CFEffectSystem>();

    private EntityUid Spawn(string id, int x)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private EntityUid Hero(bool adept = false)
    {
        var hero = Spawn("CFMirrorTestHero", 0);
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, Spawn("CFImplementMirror", 0)));
        if (adept)
            SEntMan.GetComponent<CFCombatOptionsComponent>(hero).AdeptImplement = CFImplementKind.Mirror;
        return hero;
    }

    private EntityUid Reflect(EntityUid hero, int x)
    {
        Assert.That(Mirror.TryReflect(hero, _map.Local(x, 0)), "no image");
        return Mirror.ImageOf(hero)!.Value;
    }

    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private float X(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid).X;

    private Task Load() => Load(Footprint);

    private async Task Load(Box2i footprint)
    {
        _map = await CFDevMap.Load(Pair, footprint, avoidStructures: true);
    }

    [Test]
    public async Task OnlyWithinFifteenFeet()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Assert.That(Mirror.TryReflect(hero, _map.Local(4, 0)), Is.False);
            Assert.That(Mirror.ImageOf(hero), Is.Null);
            Reflect(hero, 3);
        });
    }

    [Test]
    public async Task HarmToTheImageLandsOnTheOwner()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var image = Reflect(hero, 3);
            var foe = Spawn("CFMirrorTestFoe", 4);
            Effects.DealDamage(foe, image, 10, "Slashing", critical: false);
            Assert.That(Hp(hero), Is.EqualTo(490));

            SEntMan.System<CFConditionSystem>().ApplyCondition(image, CFConditionKind.Frightened, 2, 6f, foe, 15);
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(hero).Frightened, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task TheImageIsFairGameToAMonsterAndNotToItsOwner()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var image = Reflect(hero, 3);
            var foe = Spawn("CFMirrorTestFoe", 4);
            var factions = SEntMan.System<CFFactionSystem>();
            Assert.That(factions.CanHunt(foe, image));
            Assert.That(factions.CanHarm(hero, image), Is.False);
            Assert.That(factions.GetAlliance(hero, image), Is.EqualTo(CFAlliance.Party));
        });
    }

    [Test]
    public async Task AStrikeReachesFromTheImage()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Spawn("CFMirrorTestFoe", 4);
            Assert.That(Mirror.Reaches(hero, foe, 5), Is.False);
            Reflect(hero, 3);
            Assert.That(Mirror.Reaches(hero, foe, 5));
        });
    }

    [Test]
    public async Task MovingEndsItAndSoDoesTime()
    {
        await Load();
        EntityUid hero = default, image = default;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            image = Reflect(hero, 3);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, _map.Local(1, 0));
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Mirror.ImageOf(hero), Is.Null);
            Assert.That(SEntMan.EntityExists(image), Is.False);
            image = Reflect(hero, 3);
        });
        await Pair.RunSeconds(6.5f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(image), Is.False));
    }

    [Test]
    public async Task UsingItAgainPutsTheOwnerInTheImagesPlace()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var image = Reflect(hero, 3);
            var there = X(image);
            Assert.That(Mirror.TrySwap(hero));
            Assert.That(X(hero), Is.EqualTo(there).Within(0.1f));
            Assert.That(Mirror.ImageOf(hero), Is.Null);
        });
    }

    [TestCase(40, 5)]
    [TestCase(3, 3)]
    public async Task AnAdeptsImageShatters(int blow, int burst)
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(adept: true);
            Reflect(hero, 3);
            var foe = Spawn("CFMirrorTestFoe", 1);
            var near = Spawn("CFMirrorTestFoe", 4);
            Effects.DealDamage(foe, hero, blow, "Bludgeoning", critical: false);
            Assert.That(Mirror.ImageOf(hero), Is.Null);
            Assert.That(Hp(hero), Is.EqualTo(500 - blow));
            Assert.That(Hp(near), Is.EqualTo(500 - burst));
        });
    }

    [Test]
    public async Task AnAreaOverBothCountsThemOnce()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Reflect(hero, 3);
            var foe = Spawn("CFMirrorTestFoe", 5);
            var spell = SEntMan.Spawn("CFFireball", Robust.Shared.Map.MapCoordinates.Nullspace);
            var grid = _map.Local(0, 0).EntityId;
            var component = SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid);
            var maps = SEntMan.System<SharedMapSystem>();
            var tiles = Enumerable.Range(0, 4).Select(x => maps.TileIndicesFor(grid, component, _map.Local(x, 0))).ToHashSet();
            var found = Effects.CreaturesInTiles(spell, foe, (grid, component), tiles);
            Assert.That(found, Is.EquivalentTo(new[] { hero }));
        });
    }

    [Test]
    public async Task TheImageFlanksWithItsOwner()
    {
        await Load();
        EntityUid hero = default, foe = default;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            foe = Spawn("CFMirrorTestFoe", 1);
            var image = Reflect(hero, 2);
            var physics = SEntMan.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>();
            physics.WakeBody(hero);
            physics.WakeBody(foe);
            physics.WakeBody(image);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFFlankingSystem>().IsOffGuardTo(foe, hero)));
    }

    [Test]
    public async Task TheImageCannotBePutBehindAWall()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 0));
            Assert.That(Mirror.TryReflect(hero, _map.Local(2, 0)), Is.False);
            Assert.That(Mirror.TryReflect(hero, _map.Local(1, 0)), Is.False);
        });
    }

    [Test]
    public async Task NoSwapThroughAWallThatWentUpSince()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Reflect(hero, 2);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 0));
            Assert.That(Mirror.TrySwap(hero), Is.False);
        });
    }

    [Test]
    public async Task NoSwapOutOfAGrab()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Reflect(hero, 2);
            SEntMan.System<CFConditionSystem>().ApplyImmobilized(hero, 6f);
            Assert.That(Mirror.TrySwap(hero), Is.False);
        });
    }

    [Test]
    public async Task AnImageThatIsMovedGoesBack()
    {
        await Load();
        EntityUid hero = default, image = default;
        var there = 0f;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            image = Reflect(hero, 3);
            there = X(image);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(image, _map.Local(5, 0));
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() => Assert.That(X(image), Is.EqualTo(there).Within(0.1f)));
    }

    [Test]
    public async Task AMovingDeckDoesNotEndIt()
    {
        await Load();
        EntityUid hero = default, image = default;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            image = Reflect(hero, 3);
            var transform = SEntMan.System<SharedTransformSystem>();
            var grid = _map.Local(0, 0).EntityId;
            transform.SetWorldPosition(grid, transform.GetWorldPosition(grid) + new System.Numerics.Vector2(3f, 0f));
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(image), Is.True));
    }

    [Test]
    public async Task AStrikeActionCanBeAimedAtAFoeBesideTheImage()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var foe = Spawn("CFMirrorTestFoe", 4);
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.AddAction(hero, "CFActIntimidatingStrike")!.Value;
            var target = (action, SEntMan.GetComponent<EntityTargetActionComponent>(action));
            Assert.That(actions.ValidateEntityTarget(hero, foe, target), Is.False);
            Reflect(hero, 3);
            Assert.That(actions.ValidateEntityTarget(hero, foe, target));
        });
    }

    [Test]
    public async Task ASwingThroughBothIsOneStrike()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            var image = Reflect(hero, 2);
            var foe = Spawn("CFMirrorTestFoe", 1);
            SEntMan.GetComponent<CFAbilityScoreComponent>(foe).AbilityModifiers[CFAbility.Strength] = 60;
            var hit = new Content.Shared.Weapons.Melee.Events.MeleeHitEvent(
                new System.Collections.Generic.HashSet<EntityUid> { hero, image }, foe, foe,
                new Content.Shared.Damage.DamageSpecifier(), System.Numerics.Vector2.UnitX);
            SEntMan.EventBus.RaiseLocalEvent(foe, hit);
            Assert.That(500 - Hp(hero), Is.InRange(1, 200));
        });
    }

    [Test]
    public async Task ASaveForTheImageIsRolledByItsOwner()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            SEntMan.GetComponent<CFCombatantComponent>(hero).PrintedFortitude = 60;
            var image = Reflect(hero, 3);
            SEntMan.System<CFConditionSystem>().RollDefense(image, CFDefenseType.Fortitude, 15, out var total);
            Assert.That(total, Is.GreaterThan(60));
        });
    }

    [Test]
    public async Task AnAttachedBellCanStillBeSetToClumsy()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn("CFMirrorTestHero", 0);
            var hands = SEntMan.System<SharedHandsSystem>();
            var bell = Spawn("CFImplementBell", 0);
            var sword = Spawn("CFLongsword", 0);
            Assert.That(hands.TryPickupAnyHand(hero, sword));
            Assert.That(hands.TryPickupAnyHand(hero, bell));
            Assert.That(SEntMan.System<CFImplementAttachSystem>().TryAttach(hero, bell, sword));
            var verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(sword, hero, typeof(Verb), force: true);
            Assert.That(verbs.Select(v => v.Text), Does.Contain("Ring to make clumsy"));
        });
    }
}
