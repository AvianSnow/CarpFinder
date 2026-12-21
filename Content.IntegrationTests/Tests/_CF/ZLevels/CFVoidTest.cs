using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// The void under the open sky. The arena is a grid on a map: its floor east of the open floor is taken up, and the
/// map is given <see cref="CFVoidComponent"/>, so there is open sky beside the floor. Dexterity is extreme so a natural
/// 1 or 20 cannot change a Grab an Edge.
/// </summary>
[TestFixture]
[TestOf(typeof(CFVoidSystem))]
public sealed class CFVoidTest : GameTest
{
    /// <summary>Open floor from x = -1 to 2. From x = 2 on the floor is then taken up.</summary>
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFVoidTestHuman
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
";

    private CFDevMap _map = default!;

    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private Task Seconds(float seconds) => Pair.RunTicksSync((int) (Timing.TickRate * seconds));

    /// <summary>The arena with open sky east of x = 1, ten tiles wide, on a map that drops into the void.</summary>
    private async Task Setup(bool voidMap = true, float graceSeconds = 1f)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            if (voidMap)
                SEntMan.AddComponent<CFVoidComponent>(maps.GetMap(_map.MapId)).Grace = TimeSpan.FromSeconds(graceSeconds);

            TakeUpFloor();
        });
        await Pair.RunTicksSync(5);
    }

    private void TakeUpFloor()
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
        for (var x = 2; x <= 12; x++)
        {
            for (var y = -4; y <= 4; y++)
            {
                maps.SetTile(_map.Grid, grid, _map.Origin + new Vector2i(x, y), Tile.Empty);
            }
        }
    }

    private EntityUid Human(float x, float y, int dexterity)
    {
        var mob = SEntMan.SpawnAttachedTo("CFVoidTestHuman", _map.Local(0, 0).Offset(new System.Numerics.Vector2(x, y)));
        SEntMan.GetComponent<CFAbilityScoreComponent>(mob).AbilityModifiers[CFAbility.Dexterity] = dexterity;
        SEntMan.GetComponent<CFCombatantComponent>(mob).PrintedReflex = dexterity;
        SEntMan.System<SharedPhysicsSystem>().WakeBody(mob);
        return mob;
    }

    private bool Gone(EntityUid uid) => !SEntMan.EntityExists(uid) || SEntMan.Deleted(uid);

    private bool Slipping(EntityUid mob)
    {
        return SEntMan.TryGetComponent(mob, out CFVoidSlipComponent slip) && slip.Slipping;
    }

    private Vector2i TileOf(EntityUid uid)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
        var position = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(uid);
        return maps.CoordinatesToTile(_map.Grid, grid, position) - _map.Origin;
    }

    [Test]
    public async Task LosingFlightOverTheVoidStartsASlipInPlace()
    {
        await Setup(graceSeconds: 10f);
        EntityUid flyer = default;
        await Server.WaitPost(() =>
        {
            flyer = Human(3f, 0f, dexterity: -30);
            new CFGrantMovement { FlyFeet = 30 }.Apply(SEntMan, new CFGrantArgs(flyer, "test"));
        });

        await Seconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(flyer), Is.False);
            Assert.That(Slipping(flyer), Is.False);
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(flyer), Is.False);
            SEntMan.System<CFTerrainSystem>().Recheck(flyer);
            Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(flyer).Multiplier, Is.EqualTo(1.2f).Within(0.001f));
            var traits = SEntMan.GetComponent<CFTraitComponent>(flyer);
            traits.Traits.Remove("Flying");
            SEntMan.Dirty(flyer, traits);
        });

        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Slipping(flyer)));
    }

    [Test]
    public async Task ASlipOverTheVoidCanBeWalkedBackFrom()
    {
        await Setup(graceSeconds: 10f);
        EntityUid mob = default;

        await Server.WaitPost(() => mob = Human(3f, 0f, dexterity: -30));
        await Seconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(mob), Is.False, "It has time to get back first.");
            Assert.That(Slipping(mob), "There is no floor under it.");
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(mob), Is.False,
                "It walks as on the ground, so it can step back.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, _map.Local(0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(mob);
        });
        await Seconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(mob), Is.False);
            Assert.That(SEntMan.HasComponent<CFVoidSlipComponent>(mob), Is.False, "Back on the floor, it is let go.");
        });
    }

    [Test]
    public async Task GrabAnEdgePullsItBackOntoTheFloor()
    {
        await Setup();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = Human(3f, 0f, dexterity: 30));
        await Seconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(mob), Is.False);
            Assert.That(Slipping(mob), Is.False);
            Assert.That(TileOf(mob).X, Is.LessThanOrEqualTo(1), "It was pulled onto the floor.");
        });
    }

    [Test]
    public async Task FailingToGrabIsLostForGood()
    {
        await Setup();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = Human(3f, 0f, dexterity: -30));
        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Gone(mob), Is.False, "Not before the grace is over."));
        await Seconds(4f);
        await Server.WaitAssertion(() => Assert.That(Gone(mob), "A failed Reflex save falls into the void."));
    }

    [Test]
    public async Task WithNoFloorInReachItFalls()
    {
        await Setup();
        EntityUid mob = default;

        // Five tiles from the floor: Grab an Edge reaches 10 feet.
        await Server.WaitPost(() => mob = Human(6f, 0f, dexterity: 30));
        await Seconds(4.5f);
        await Server.WaitAssertion(() => Assert.That(Gone(mob), "There was nothing to grab."));
    }

    [Test]
    public async Task AnItemOverTheVoidIsLostAtOnce()
    {
        await Setup();
        EntityUid lost = default;
        EntityUid kept = default;
        EntityUid underfoot = default;

        await Server.WaitPost(() =>
        {
            lost = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(3, 0));
            kept = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0));
        });
        await Seconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(lost), "It fell.");
            Assert.That(Gone(kept), Is.False, "It lies on the floor.");
        });

        // Taking up the floor under something drops it.
        await Server.WaitPost(() =>
        {
            underfoot = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(1, 0));
        });
        await Seconds(0.5f);
        await Server.WaitPost(() =>
        {
            var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
            SEntMan.System<SharedMapSystem>().SetTile(_map.Grid, grid, _map.Origin + new Vector2i(1, 0), Tile.Empty);
        });
        await Seconds(2.5f);
        await Server.WaitAssertion(() => Assert.That(Gone(underfoot), "The floor under it was taken up."));
    }

    [Test]
    public async Task AMapWithoutTheVoidDropsNothing()
    {
        await Setup(voidMap: false);
        EntityUid mob = default;
        EntityUid item = default;

        await Server.WaitPost(() =>
        {
            mob = Human(3f, 0f, dexterity: -30);
            item = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(4, 0));
        });
        await Seconds(4f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(mob), Is.False);
            Assert.That(Gone(item), Is.False);
            Assert.That(SEntMan.HasComponent<CFVoidSlipComponent>(mob), Is.False);
        });
    }

    /// <summary>
    /// A CP14 cliff mapped over the sky at an island's edge cannot be anchored to an empty tile. It stays static, where
    /// before it was a loose body that walking into pushed off into the void.
    /// </summary>
    [Test]
    public async Task AMappedCliffHoldsItsPlace()
    {
        await Setup();
        EntityUid cliff = default;

        await Server.WaitPost(() => cliff = SEntMan.SpawnAttachedTo("CFCliff", _map.Local(2, 0)));
        await Seconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(cliff), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(cliff).Anchored, Is.False, "Nothing anchors to an empty tile.");
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(cliff).BodyType, Is.EqualTo(BodyType.Static));
        });
    }
}
