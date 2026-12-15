using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Shared.CF.GOAP;
using Content.Server.CF.Companions;
using Content.Shared.CF.ZLevels.Ledge;
using Content.Server.CF.GOAP.Steering;
using Content.Server.CF.Outdoors;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Gravity;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Content.Shared.Movement.Components;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// GOAP between levels: it finds stairs, walks up and down them to a place, follows its target up, and a companion
/// follows its master by stairs, ladders and holes, or appears beside them when there is no way at all.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGOAPLevelWaySystem))]
public sealed class CFGOAPLevelTest : GameTest
{
    private const int TicksPerSecond = 30;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLevelTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFMobGiantRat
  id: CFLevelTestRat
  components:
  # Hunting only: no idling, wandering or going home, so it never finds a stair by chance.
  - type: CFGOAP
    tactics: Beast
    goals: [ KillTarget, HuntTarget, Investigate ]
    actions: [ Strike, Close, FollowScent, GoToLkp, CheckNode, LookAround ]

# A companion on a short leash, so walking to a way far from where it last stood with its master would set it off.
- type: entity
  parent: CFSummon
  id: CFLevelTestCompanion
  components:
  - type: CFGOAPLair
    engageTiles: 12
    leashTiles: 2
    chaseTime: 1
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
";

    private readonly List<(MapId Map, Entity<MapGridComponent> Grid)> _levels = new();

    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private SharedTransformSystem Xform => SEntMan.System<SharedTransformSystem>();

    [SetUp]
    public void Reset()
    {
        _levels.Clear();
    }

    /// <summary>
    /// A level of plating <paramref name="half"/> tiles each way from the middle, walled round, with breathable air.
    /// </summary>
    private MapId Level(int half = 4)
    {
        var mapUid = Maps.CreateMap(out var id);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(mapUid);
        var grid = Maps.CreateGridEntity(id);

        // A sky map has no gravity of its own, and a grid without it leaves everyone gliding about weightless.
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        SEntMan.Dirty(grid, gravity);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -half; x <= half; x++)
        {
            for (var y = -half; y <= half; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        // A wall round the edge, so nothing wanders off the side and falls to the level below.
        for (var i = -half; i <= half; i++)
        {
            foreach (var tile in new[] { new Vector2i(i, -half), new Vector2i(i, half), new Vector2i(-half, i), new Vector2i(half, i) })
            {
                SEntMan.SpawnAtPosition("WallSolid", Maps.GridTileToLocal(grid.Owner, grid.Comp, tile));
            }
        }

        _levels.Add((id, grid));
        return id;
    }

    /// <summary>Joins levels into one network, from the lowest up.</summary>
    private void Combine(params MapId[] maps)
    {
        var network = Levels.CreateMapNetwork();
        var depths = new Dictionary<EntityUid, int>();
        for (var i = 0; i < maps.Length; i++)
        {
            depths[Maps.GetMapOrInvalid(maps[i])] = i;
        }

        Assert.That(Levels.TryAddMapsIntoNetwork(network, depths));
    }

    private void Open(MapId map, int x, int y)
    {
        var (_, grid) = _levels.Find(l => l.Map == map);
        Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), Tile.Empty);
    }

    private EntityCoordinates At(MapId map, int x, int y)
    {
        var (_, grid) = _levels.Find(l => l.Map == map);
        return Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y));
    }

    private Vector2 World(MapId map, int x, int y) => Xform.ToMapCoordinates(At(map, x, y)).Position;

    /// <summary>A stone stair on the low level at the tile given, climbing north, with the tile above its top open.</summary>
    private EntityUid Stairs(MapId low, MapId high, int x, int y)
    {
        Open(high, x, y);
        return SEntMan.SpawnAtPosition("CFZLevelStairsStone", At(low, x, y));
    }

    private EntityUid Spawn(string id, MapId map, int x, int y) => SEntMan.SpawnAtPosition(id, At(map, x, y));

    private MapId MapOf(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).MapID;

    private List<CFGOAPLevelWay> Ways(EntityUid creature, bool companionWays = false)
    {
        var ways = new List<CFGOAPLevelWay>();
        SEntMan.System<CFGOAPLevelWaySystem>().CollectWays(creature, companionWays, ways);
        return ways;
    }


    /// <summary>Runs the game until <paramref name="done"/> holds, checking twice a second, for at most that long.</summary>
    private async Task<bool> Until(int seconds, Func<bool> done)
    {
        for (var i = 0; i < seconds * 2; i++)
        {
            await Pair.RunTicksSync(TicksPerSecond / 2);
            var ok = false;
            await Server.WaitPost(() => ok = done());
            if (ok)
                return true;
        }

        return false;
    }

    private bool Near(EntityUid uid, MapId map, int x, int y, float tiles)
    {
        var at = Xform.GetMapCoordinates(uid);
        return at.MapId == map && Vector2.Distance(at.Position, World(map, x, y)) <= tiles;
    }

    /// <summary>Sends a monster to look at a place, as if it had last seen someone there.</summary>
    private void Investigate(EntityUid monster, MapId map, int x, int y)
    {
        var goap = SEntMan.GetComponent<CFGOAPComponent>(monster);
        goap.Lkp = new MapCoordinates(World(map, x, y), map);
        goap.LkpReached = false;
    }

    [Test]
    public async Task TheStairIsAWayUpAndDown()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);

            var below = Spawn("CFLevelTestHero", low, 0, -3);
            var above = Spawn("CFLevelTestHero", high, 3, 3);

            var up = Ways(below);
            Assert.That(up, Has.Count.EqualTo(1));
            Assert.That(up[0].Kind, Is.EqualTo(CFGOAPLevelWayKind.Stair));
            Assert.That(up[0].Offset, Is.EqualTo(1));
            Assert.That(up[0].From, Is.EqualTo(low));
            Assert.That(up[0].To, Is.EqualTo(high));
            Assert.That(Vector2.Distance(up[0].Entry, World(low, 0, -1)), Is.LessThan(0.01f), "Walked onto from the south.");
            Assert.That(Vector2.Distance(up[0].Exit, World(high, 0, 1)), Is.LessThan(0.01f), "Left to the north, above.");

            var down = Ways(above);
            Assert.That(down, Has.Count.EqualTo(1));
            Assert.That(down[0].Offset, Is.EqualTo(-1));
            Assert.That(Vector2.Distance(down[0].Entry, World(high, 0, 1)), Is.LessThan(0.01f));
            Assert.That(Vector2.Distance(down[0].Exit, World(low, 0, -1)), Is.LessThan(0.01f));
        });
    }

    [Test]
    public async Task ItWalksUpAStairToAPlaceAbove()
    {
        MapId low = default, high = default;
        EntityUid rat = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            rat = Spawn("CFLevelTestRat", low, 0, -3);
            Investigate(rat, high, 2, 2);
        });

        Assert.That(await Until(15, () => Near(rat, high, 2, 2, 1.5f)), "It climbs the stair and goes to the place above.");
    }

    [Test]
    public async Task ItWalksDownAStair()
    {
        MapId low = default, high = default;
        EntityUid rat = default;
        await Server.WaitPost(() =>
        {
            // The stair is well past where it wanders, so it cannot stumble down the opening by chance.
            low = Level(6);
            high = Level(6);
            Combine(low, high);
            Stairs(low, high, -3, -3);
            rat = Spawn("CFLevelTestRat", high, 5, 5);
            Investigate(rat, low, 0, -5);
        });

        Assert.That(await Until(15, () => Near(rat, low, 0, -5, 1.5f)), "It goes down the stair to the place below.");
    }

    [Test]
    public async Task AMonsterFollowsItsTargetUpAStair()
    {
        MapId low = default, high = default;
        EntityUid rat = default, hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            rat = Spawn("CFLevelTestRat", low, 0, -3);
            hero = Spawn("CFLevelTestHero", low, 1, -1);
        });

        Assert.That(await Until(5, () => SEntMan.GetComponent<CFGOAPComponent>(rat).Target == hero), "It goes for the hero.");

        // The hero climbs out of sight.
        await Server.WaitPost(() => Xform.SetCoordinates(hero, At(high, 0, 2)));

        Assert.That(await Until(15, () => MapOf(rat) == high), "It follows up the stair the hero took.");
    }

    [Test]
    public async Task TheOwlbearFollowsUpAStair()
    {
        MapId low = default, high = default;
        EntityUid owlbear = default, hero = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            owlbear = Spawn("CFMobOwlbear", low, 0, -3);
            hero = Spawn("CFLevelTestHero", low, 1, -1);
        });

        Assert.That(await Until(5, () => SEntMan.GetComponent<CFGOAPComponent>(owlbear).Target == hero), "It goes for the hero.");
        await Server.WaitPost(() => Xform.SetCoordinates(hero, At(high, 0, 2)));
        Assert.That(await Until(15, () => MapOf(owlbear) == high), "It follows up the stair the hero took.");
    }

    private EntityUid Companion(EntityUid master, MapId map, int x, int y, string id = "CFSummon")
    {
        var companion = Spawn(id, map, x, y);
        SEntMan.System<CFCompanionSystem>().Bind(master, companion);
        return companion;
    }

    [Test]
    public async Task ACompanionFollowsItsMasterUpAStair()
    {
        MapId low = default, high = default;
        EntityUid companion = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            var master = Spawn("CFLevelTestHero", high, 2, 2);
            companion = Companion(master, low, 0, -3);
        });

        Assert.That(await Until(9, () => MapOf(companion) == high), "It takes the stair up after its master, before it would give up and appear.");
    }

    [Test]
    public async Task ACompanionClimbsALadderAfterItsMaster()
    {
        MapId low = default, high = default;
        EntityUid companion = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            SEntMan.SpawnAtPosition("CFWallStonebrick", At(low, 0, 1));
            SEntMan.SpawnAtPosition("CFWoodenLadder", At(low, 0, 0));
            Open(high, 0, 0);
            var master = Spawn("CFLevelTestHero", high, 0, 2);
            companion = Companion(master, low, 0, -3);
        });

        Assert.That(await Until(9, () => MapOf(companion) == high), "It climbs the ladder up after its master, before it would give up and appear.");
    }

    [Test]
    public async Task ACompanionDropsThroughAHoleToItsMaster()
    {
        MapId low = default;
        EntityUid companion = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 2, 0);
            var master = Spawn("CFLevelTestHero", low, 2, -2);
            companion = Companion(master, high, -2, 0);
        });

        Assert.That(await Until(9, () => MapOf(companion) == low), "It drops through the hole to its master, before it would give up and appear.");
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<CFLedgeGraceComponent>(companion), Is.False, "It did not hang at the edge."));
    }

    [Test]
    public async Task ACompanionWithNoWayAppearsBesideItsMaster()
    {
        MapId low = default;
        EntityUid companion = default, master = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            master = Spawn("CFLevelTestHero", low, 2, 2);
            companion = Companion(master, high, -2, -2);
        });

        Assert.That(await Until(12, () =>
        {
            var a = Xform.GetMapCoordinates(companion);
            var b = Xform.GetMapCoordinates(master);
            return a.MapId == b.MapId && Vector2.Distance(a.Position, b.Position) <= 1.5f;
        }), "With no way down, it appears beside its master.");
    }

    /// <summary>Across, its trip is over: nothing is left that would steer it back or skip the ledge grace.</summary>
    [Test]
    public async Task OnceDownAHoleItLeavesTheWayBehind()
    {
        MapId low = default;
        EntityUid companion = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 2, 0);
            var master = Spawn("CFLevelTestHero", low, 2, -2);
            companion = Companion(master, high, -2, 0);
        });

        Assert.That(await Until(9, () => MapOf(companion) == low));
        await Pair.RunTicksSync(3 * TicksPerSecond);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFGOAPSteeringComponent>(companion).LevelWay, Is.Null, "The way is forgotten.");
            Assert.That(SEntMan.HasComponent<CFDropOnPurposeComponent>(companion), Is.False, "It teeters at edges again.");
        });
    }

    /// <summary>A home on a level it has no way back to is as good as none: it does not stand forever trying.</summary>
    [Test]
    public async Task AHomeItCannotReachCountsAsHome()
    {
        MapId low = default, high = default;
        EntityUid rat = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            high = Level();
            Combine(low, high);
            rat = Spawn("CFLevelTestRat", high, 0, 0);
        });

        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitPost(() => SEntMan.GetComponent<CFGOAPComponent>(rat).Home = At(low, 0, 0));
        await Pair.RunTicksSync(TicksPerSecond);
        await Server.WaitAssertion(() =>
            Assert.That(CFGOAPSystem.Knows(SEntMan.GetComponent<CFGOAPComponent>(rat), CFGOAPFact.AtHome),
                "No stair leads down, so it is not trying to go home."));
    }

    /// <summary>Its leash is for its own level: following its master to another, the walk to the stair does not trip it.</summary>
    [Test]
    public async Task TheLeashDoesNotHoldACompanionBackFromItsMastersLevel()
    {
        MapId high = default;
        EntityUid companion = default;
        await Server.WaitPost(() =>
        {
            var low = Level();
            high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            var master = Spawn("CFLevelTestHero", high, 2, 2);
            companion = Companion(master, low, 3, -3, "CFLevelTestCompanion");
        });

        Assert.That(await Until(9, () => MapOf(companion) == high), "It reaches the stair and goes up.");
    }

    /// <summary>A way whose entry it cannot get to is given up, so a companion with nowhere else to go rejoins.</summary>
    [Test]
    public async Task AWayItCannotGetToIsGivenUp()
    {
        MapId low = default;
        EntityUid companion = default, master = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            Stairs(low, high, 0, 0);
            // The stair's foot and sides are walled off.
            foreach (var (x, y) in new[] { (-1, -1), (0, -2), (1, -1), (-1, -2), (1, -2), (-1, 0), (1, 0) })
            {
                SEntMan.SpawnAtPosition("WallSolid", At(low, x, y));
            }

            master = Spawn("CFLevelTestHero", high, 2, 2);
            companion = Companion(master, low, 0, -3);
        });

        Assert.That(await Until(40, () => MapOf(companion) == MapOf(master)), "It gives the stair up and appears beside its master.");
    }

    /// <summary>A hole is not a way for one too weak to survive the drop, such as a familiar.</summary>
    [Test]
    public async Task AFrailCompanionDoesNotDrop()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 2, 0);
            var master = Spawn("CFLevelTestHero", low, 2, -2);
            var companion = Companion(master, high, -2, 0);
            SEntMan.GetComponent<CFCombatantComponent>(companion).CurrentHp = 3;
            Assert.That(Ways(companion, companionWays: true).Exists(w => w.Kind == CFGOAPLevelWayKind.Hole), Is.False);
        });
    }

    /// <summary>A hole entered from a wall's tile is no way: the wall stands on floor.</summary>
    [Test]
    public async Task AHoleIsNotEnteredThroughAWall()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Level();
            var high = Level();
            Combine(low, high);
            Open(high, 0, 0);
            foreach (var (x, y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                SEntMan.SpawnAtPosition("WallSolid", At(high, x, y));
            }

            var companion = Spawn("CFSummon", high, 2, 2);
            Assert.That(Ways(companion, companionWays: true).Exists(w => w.Kind == CFGOAPLevelWayKind.Hole), Is.False);
        });
    }

    /// <summary>Only a creature crossing a ladder on purpose climbs it: one that merely walks into its wall does not.</summary>
    [Test]
    public async Task AnAiThatOnlyWalksIntoALadderStaysPut()
    {
        MapId low = default;
        EntityUid npc = default;
        await Server.WaitPost(() =>
        {
            low = Level();
            var high = Level();
            Combine(low, high);
            SEntMan.SpawnAtPosition("CFWallStonebrick", At(low, 0, 1));
            SEntMan.SpawnAtPosition("CFWoodenLadder", At(low, 0, 0));
            Open(high, 0, 0);
            npc = Spawn("CFLevelTestHero", low, 0, 0);
        });

        for (var i = 0; i < 4 * TicksPerSecond; i++)
        {
            await Server.WaitPost(() =>
            {
                var mover = SEntMan.GetComponent<InputMoverComponent>(npc);
                mover.CurTickSprintMovement = Vector2.UnitY;
                mover.LastInputTick = Server.ResolveDependency<IGameTiming>().CurTick;
                mover.LastInputSubTick = ushort.MaxValue;
            });
            await Pair.RunTicksSync(1);
        }

        await Server.WaitAssertion(() => Assert.That(MapOf(npc), Is.EqualTo(low), "It did not climb."));
    }
}
