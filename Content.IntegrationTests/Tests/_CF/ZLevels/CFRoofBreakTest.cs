using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Construction.Components;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// A roof slope breaks in three stages: the whole slope, then a wooden roof frame, then a hole onto the room below.
/// A hit of any size only takes one stage. A staircase frame never opens a hole.
/// </summary>
[TestFixture]
public sealed class CFRoofBreakTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly ProtoId<Content.Shared.Construction.Prototypes.ConstructionGraphPrototype> StairsGraph = "CFZLevelStairs";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFRoofBreakTestFaller
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60
  - type: CFAbilityScore
";

    private MapId _low;
    private MapId _high;
    private Entity<MapGridComponent> _lowGrid;
    private Entity<MapGridComponent> _highGrid;

    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private IGameTiming Timing => Server.ResolveDependency<IGameTiming>();

    private Task Seconds(float seconds) => Pair.RunTicksSync((int) (Timing.TickRate * seconds));

    private async Task TwoLevels()
    {
        await Server.WaitPost(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            Maps.CreateMap(out _low);
            _lowGrid = Maps.CreateGridEntity(_low);
            Maps.CreateMap(out _high);
            _highGrid = Maps.CreateGridEntity(_high);
            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                {
                    Maps.SetTile(_lowGrid.Owner, _lowGrid.Comp, new Vector2i(x, y), new Tile(tiles["Plating"].TileId));
                    Maps.SetTile(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y), new Tile(tiles["CFRoofRed"].TileId));
                }
            }

            var network = Levels.CreateMapNetwork();
            Assert.That(Levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int>
            {
                [Maps.GetMapOrInvalid(_low)] = 0,
                [Maps.GetMapOrInvalid(_high)] = 1,
            }));
        });
    }

    private EntityCoordinates At(int x, int y) => Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y));

    private EntityUid Spawn(string proto, int x, int y, double degrees = 0)
    {
        var uid = SEntMan.SpawnAtPosition(proto, At(x, y));
        if (degrees != 0)
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(uid, Angle.FromDegrees(degrees));
        return uid;
    }

    private void Hit(EntityUid uid, int amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Blunt"] = amount;
        SEntMan.System<DamageableSystem>().TryChangeDamage(uid, damage, ignoreResistances: true);
    }

    private List<EntityUid> On(int x, int y)
    {
        return Maps.GetAnchoredEntities(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y)).ToList();
    }

    private string Proto(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;

    private EntityUid? Find(int x, int y, string proto) => On(x, y).Cast<EntityUid?>().FirstOrDefault(e => Proto(e!.Value) == proto);

    private bool Empty(int x, int y) => Maps.GetTileRef(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y)).Tile.IsEmpty;

    private int Dropped(string proto)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == proto)
                count += SEntMan.TryGetComponent(uid, out StackComponent stack) ? stack.Count : 1;
        }

        return count;
    }

    [Test]
    public async Task ASlopeBecomesAFrameTurnedTheSame()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            var slope = Spawn("CFZLevelStairsRoofRedCorner", 0, 0, 90);
            Hit(slope, 30);

            var frame = Find(0, 0, "CFZLevelRoofFrameCorner");
            Assert.That(frame, Is.Not.Null, "The slope became a roof frame of its shape.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(frame!.Value).LocalRotation.Degrees,
                Is.EqualTo(90).Within(0.01), "The frame keeps the slope's turn.");
            Assert.That(Empty(0, 0), Is.False);
            Assert.That(Dropped("CFFloorTileRoofRed"), Is.EqualTo(1), "One roof tile dropped.");
        });
    }

    [Test]
    public async Task TheFrameBreaksIntoAHole()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            Hit(Spawn("CFZLevelStairsRoofRed", 0, 0), 30);
            var frame = Find(0, 0, "CFZLevelRoofFrame");
            Assert.That(frame, Is.Not.Null);
            Hit(frame!.Value, 20);
            Assert.That(Empty(0, 0), Is.True, "Its own tile is open.");
            Assert.That(Empty(0, 1), Is.True, "So is the tile the slope climbed toward.");
            Assert.That(Empty(1, 0), Is.False, "Nothing else is.");
            Assert.That(Dropped("CFWoodenPlanks1"), Is.GreaterThan(0), "Planks dropped.");
        });
    }

    [Test]
    public async Task AStrikeBreaksASlopeIntoAFrame()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            var breaker = SEntMan.System<Content.Shared.CF.Combat.CFObjectBreakSystem>();
            var slope = Spawn("CFZLevelStairsRoofRed", 0, 0, 90);
            breaker.Break(null, slope);
            var frame = Find(0, 0, "CFZLevelRoofFrame");
            Assert.That(frame, Is.Not.Null, "A roof frame stands.");
            Assert.That(SEntMan.GetComponent<TransformComponent>(frame!.Value).LocalRotation.Degrees,
                Is.EqualTo(90).Within(0.01));
            Assert.That(Empty(0, 0), Is.False);
            breaker.Break(null, frame.Value);
            Assert.That(Empty(0, 0), Is.True, "A second break leaves a hole.");
        });
    }

    [Test]
    public async Task ACornerFrameOpensOnlyItsOwnTile()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            Hit(Spawn("CFZLevelStairsRoofRedCorner", 0, 0), 30);
            Hit(Find(0, 0, "CFZLevelRoofFrameCorner")!.Value, 20);
            Assert.That(Empty(0, 0), Is.True);
            Assert.That(Empty(0, 1), Is.False);
        });
    }

    [Test]
    public async Task AWallBehindStaysFloor()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            Spawn("CFWallBrickBrown", 0, 1);
            Hit(Spawn("CFZLevelStairsRoofRed", 0, 0), 30);
            Hit(Find(0, 0, "CFZLevelRoofFrame")!.Value, 20);
            Assert.That(Empty(0, 0), Is.True);
            Assert.That(Empty(0, 1), Is.False, "A hard thing on it keeps the tile.");
        });
    }

    [Test]
    public async Task ASlopeBehindStaysFloor()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            var other = Spawn("CFZLevelStairsRoofRed", 0, 1);
            Hit(Spawn("CFZLevelStairsRoofRed", 0, 0), 30);
            Hit(Find(0, 0, "CFZLevelRoofFrame")!.Value, 20);
            Assert.That(Empty(0, 0), Is.True);
            Assert.That(Empty(0, 1), Is.False, "The tile under another slope stays floor.");
            Assert.That(SEntMan.Deleted(other), Is.False);
            Assert.That(Find(0, 1, "CFZLevelStairsRoofRed"), Is.Not.Null);
        });
    }

    [Test]
    public async Task TheHoleFollowsTheTurnOfTheSlope()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            Hit(Spawn("CFZLevelStairsRoofRed", 0, 0, 90), 30);
            Hit(Find(0, 0, "CFZLevelRoofFrame")!.Value, 20);
            Assert.That(Empty(0, 0), Is.True);
            Assert.That(Empty(-1, 0), Is.True, "Turned a quarter, the slope climbs west.");
            Assert.That(Empty(0, 1), Is.False);
        });
    }

    [Test]
    public async Task OneHugeHitLeavesAFrame()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            var slope = Spawn("CFZLevelStairsRoofRed", 0, 0);
            Hit(slope, 500);
            Assert.That(Find(0, 0, "CFZLevelRoofFrame"), Is.Not.Null, "A frame stands.");
            Assert.That(Empty(0, 0), Is.False, "The tile is not empty.");
        });
    }

    /// <summary>
    /// In a house the slopes stand on the rim, over the top of the storey's outer wall. When the frame breaks, its own
    /// tile stays as roof there, and only the tile behind it, over the room, opens: nobody is dropped into a wall.
    /// </summary>
    [Test]
    public async Task OverAWallTopTheFramesOwnTileStays()
    {
        await TwoLevels();
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAtPosition("CFWallStone", Maps.GridTileToLocal(_lowGrid.Owner, _lowGrid.Comp, new Vector2i(0, 0)));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Hit(Spawn("CFZLevelStairsRoofRed", 0, 0), 30);
            var frame = Find(0, 0, "CFZLevelRoofFrame");
            Assert.That(frame, Is.Not.Null);
            Hit(frame!.Value, 20);
            Assert.That(Empty(0, 0), Is.False, "Over the wall top the roof tile stays.");
            Assert.That(Empty(0, 1), Is.True, "The tile behind, over the room, opens.");
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(0, 0, "CFZLevelRoofFrame"), Is.Null, "The frame itself is gone.");
        });
    }

    [Test]
    public async Task TheHoleDropsIntoTheRoom()
    {
        await TwoLevels();
        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            var slope = Spawn("CFZLevelStairsRoofRed", 0, 0);
            mob = SEntMan.SpawnAtPosition("CFRoofBreakTestFaller", At(0, 1));
            Hit(slope, 30);
            Hit(Find(0, 0, "CFZLevelRoofFrame")!.Value, 20);
        });

        await Seconds(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(mob).MapID, Is.EqualTo(_low),
                "Standing where the roof opened, it falls into the room below.");
        });
    }

    [Test]
    public async Task AStaircaseFrameNeverOpensAHole()
    {
        await TwoLevels();
        await Server.WaitAssertion(() =>
        {
            var frame = Spawn("CFZLevelStairsFrame", 0, 0);
            Hit(frame, 500);
            Assert.That(SEntMan.Deleted(frame) || SEntMan.IsQueuedForDeletion(frame), "The frame broke.");
            Assert.That(Empty(0, 0), Is.False, "Its tile is still floor.");
            Assert.That(Empty(0, 1), Is.False);
        });
    }

    [Test]
    public void TheGraphHasAnEdgeFromEachRoofFrameToEachSlope()
    {
        var protos = Server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
        var graph = protos.Index(StairsGraph);
        foreach (var shape in new[] { "", "Corner", "CornerInner" })
        {
            var node = graph.Nodes["CFZLevelRoofFrame" + shape];
            foreach (var colour in new[] { "Red", "Green", "Blue" })
                Assert.That(node.Edges.Any(e => e.Target == $"CFZLevelStairsRoof{colour}{shape}"));
            Assert.That(node.Edges.Any(e => e.Target == "start"), "It can be pried apart.");
        }
    }
}

/// <summary>Roof tiles hammered onto a roof frame make a slope again.</summary>
[TestFixture]
public sealed class CFRoofBreakConstructionTest : InteractionTest
{
    [Test]
    public async Task RoofTilesMendAFrame()
    {
        await SpawnTarget("CFZLevelRoofFrame");
        await InteractUsing("CFFloorTileRoofRed", 2);
        await InteractUsing("CFLightHammer");
        await AwaitDoAfters();
        Assert.That(SComp<ConstructionComponent>(STarget!.Value).Node, Is.EqualTo("CFZLevelStairsRoofRed"));
    }
}
