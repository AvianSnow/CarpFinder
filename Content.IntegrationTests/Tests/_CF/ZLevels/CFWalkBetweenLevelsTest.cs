using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Outdoors;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Gravity;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// A player who only keeps walking gets up every kind of way and out onto the floor above, and back down again. The
/// level above is a building's floor, a grid on a map with no gravity of its own, or a planet's ground, where the map is
/// the grid and has gravity.
/// </summary>
[TestFixture]
public sealed class CFWalkBetweenLevelsTest : GameTest
{
    private const int Half = 6;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    private Entity<MapGridComponent> Level(bool planet)
    {
        var map = Maps.CreateMap(out var id);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
        Entity<MapGridComponent> grid = planet
            ? (map, SEntMan.EnsureComponent<MapGridComponent>(map))
            : Maps.CreateGridEntity(id);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = gravity.Enabled = true;
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -Half; x <= Half; x++)
        {
            for (var y = -Half; y <= Half; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        return grid;
    }

    private async Task Key(BoundKeyFunction key, BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var input = Client.ResolveDependency<IInputManager>();
            var timing = Client.ResolveDependency<IGameTiming>();
            var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                input.NetworkBindMap.KeyFunctionID(key)) { State = state };
            CEntMan.System<InputSystem>().HandleInputCommand(Client.Session, key, message);
        });
    }

    /// <summary>Holds a key until the hero is where it should be, or for ten seconds. Says where it ended.</summary>
    private async Task<bool> Walk(BoundKeyFunction key, EntityUid hero, System.Func<TransformComponent, Vector2, bool> there)
    {
        await Key(key, BoundKeyState.Down);
        var arrived = false;
        for (var tick = 0; tick < 300 && !arrived; tick++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var xform = SEntMan.GetComponent<TransformComponent>(hero);
                arrived = there(xform, SEntMan.System<SharedTransformSystem>().GetWorldPosition(xform));
            });
        }

        await Key(key, BoundKeyState.Up);
        await Pair.RunTicksSync(20);
        return arrived;
    }

    private string Where(EntityUid hero)
    {
        var xform = SEntMan.GetComponent<TransformComponent>(hero);
        var z = SEntMan.GetComponent<CFZPhysicsComponent>(hero);
        return $"level {z.CurrentZLevel}, height {z.LocalPosition:F2}, at {SEntMan.System<SharedTransformSystem>().GetWorldPosition(xform)}";
    }

    [Test]
    public async Task KeepWalkingUpAndDown(
        [Values("CFWoodenLadder", "CFZLevelStairsStone", "CFZLevelStairsStoneCorner", "CFZLevelStairsDirtCliff")] string way,
        [Values] bool planet)
    {
        var (hero, low, high) = await Setup(way, planet);

        var highMap = SEntMan.GetComponent<TransformComponent>(high).MapUid;
        var up = await Walk(EngineKeyFunctions.MoveUp, hero, (xform, at) => xform.MapUid == highMap && at.Y > 2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(up, $"Walking on, it comes out on the floor above: {Where(hero)}");
            Assert.That(SEntMan.GetComponent<CFZPhysicsComponent>(hero).LocalPosition, Is.EqualTo(0f).Within(0.01f), "On its feet.");
        });

        var lowMap = SEntMan.GetComponent<TransformComponent>(low).MapUid;
        var down = await Walk(EngineKeyFunctions.MoveDown, hero, (xform, at) => xform.MapUid == lowMap && at.Y < -1f);
        await Server.WaitAssertion(() => Assert.That(down, $"And back down the same way: {Where(hero)}"));
    }

    /// <summary>At the top of a ladder every side is a way off it, not only the one over the wall.</summary>
    [Test]
    public async Task ALadderIsLeftOnAnySide([Values("MoveLeft", "MoveRight", "MoveDown")] string side, [Values] bool planet)
    {
        var (hero, _, high) = await Setup("CFWoodenLadder", planet);
        var highMap = SEntMan.GetComponent<TransformComponent>(high).MapUid;

        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        for (var tick = 0; tick < 300 && SEntMan.GetComponent<TransformComponent>(hero).MapUid != highMap; tick++)
        {
            await Pair.RunTicksSync(1);
        }

        // It is already moving on over the wall: back to the middle of the opening, still on the ladder.
        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(hero, Vector2.Zero);
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(hero, new Vector2(0.5f, 0.5f));
        });

        var off = await Walk(new BoundKeyFunction(side), hero,
            (xform, at) => xform.MapUid == highMap && (at - new Vector2(0.5f, 0.5f)).Length() > 1.5f);
        await Server.WaitAssertion(() => Assert.That(off, $"It steps off that side of the opening: {Where(hero)}"));
    }

    /// <summary>Two levels with a way up on the middle tile, climbing north, and the hero two tiles south of it.</summary>
    private async Task<(EntityUid Hero, Entity<MapGridComponent> Low, Entity<MapGridComponent> High)> Setup(string way, bool planet)
    {
        EntityUid hero = default;
        Entity<MapGridComponent> low = default;
        Entity<MapGridComponent> high = default;
        await Server.WaitPost(() =>
        {
            low = Level(false);
            high = Level(planet);
            var levels = SEntMan.System<CFZLevelsSystem>();
            Assert.That(levels.TryAddMapsIntoNetwork(levels.CreateMapNetwork(), new Dictionary<EntityUid, int>
            {
                { SEntMan.GetComponent<TransformComponent>(low).MapUid!.Value, 0 },
                { SEntMan.GetComponent<TransformComponent>(high).MapUid!.Value, 1 },
            }));

            if (way == "CFWoodenLadder")
                SEntMan.SpawnAtPosition("CFWallStonebrick", Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(0, 1)));

            SEntMan.SpawnAtPosition(way, Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(0, 0)));
            Maps.SetTile(high.Owner, high.Comp, new Vector2i(0, 0), Tile.Empty);
            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(0, -2)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);
        return (hero, low, high);
    }
}
