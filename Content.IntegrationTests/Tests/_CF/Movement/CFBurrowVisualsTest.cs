using Content.Client.CF.Movement;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Movement;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Movement;

[TestFixture]
[TestOf(typeof(CFBurrowVisualsSystem))]
public sealed class CFBurrowVisualsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task DiggingFollowsMovementAndSoilOnTheSameMap()
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        EntityUid mole = default;
        NetEntity net = default;

        void Ground(string floor)
        {
            var tile = Server.ResolveDependency<ITileDefinitionManager>()[floor];
            var grid = SEntMan.GetComponent<MapGridComponent>(arena.Grid);
            SEntMan.System<SharedMapSystem>().SetTile(arena.Grid, grid, arena.Local(0, 0), new Tile(tile.TileId));
        }

        void Move(bool moving)
        {
            var ev = new SpriteMoveEvent(moving);
            SEntMan.EventBus.RaiseLocalEvent(mole, ref ev);
        }

        await Server.WaitAssertion(() =>
        {
            Ground("CFFloorDirt");
            mole = SEntMan.SpawnAttachedTo("CFCompanionMole", arena.Local(0, 0));
            net = SEntMan.GetNetEntity(mole);
            Assert.That(SEntMan.HasComponent<CFBurrowerComponent>(mole));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, mole);
        });
        await Pair.RunTicksSync(30);

        async Task Check(bool moving, bool digging)
        {
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                CEntMan.FrameUpdate(1f / 60f);
                var local = CEntMan.GetEntity(net);
                Assert.That(CEntMan.GetComponent<SpriteMovementComponent>(local).IsMoving, Is.EqualTo(moving));
                var sprite = CEntMan.GetComponent<SpriteComponent>(local);
                var sprites = CEntMan.System<SpriteSystem>();
                foreach (var key in new[] { "cf-burrow-soil", "cf-burrow-debris" })
                {
                    var visible = sprites.LayerMapTryGet((local, sprite), key, out var index, false)
                        && sprites.TryGetLayer((local, sprite), index, out var layer, false) && layer.Visible;
                    Assert.That(visible, Is.EqualTo(digging), key);
                }
            });
            await Server.WaitAssertion(() =>
            {
                var transform = SEntMan.GetComponent<TransformComponent>(mole);
                Assert.That(transform.MapID, Is.EqualTo(arena.MapId));
                Assert.That(transform.GridUid, Is.EqualTo(arena.Grid));
            });
        }

        await Check(false, false);
        await Server.WaitPost(() => Move(true));
        await Check(true, true);
        await Server.WaitPost(() => Ground("CFFloorOakWoodPlanks"));
        await Check(true, false);
        await Server.WaitPost(() => Ground("CFFloorGrass"));
        await Check(true, true);
        await Server.WaitPost(() => Move(false));
        await Check(false, false);
    }
}
