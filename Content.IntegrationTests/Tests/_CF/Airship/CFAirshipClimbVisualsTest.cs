using System.Numerics;
using Content.Client.CF.Airship;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Airship;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Airship;

[TestFixture]
[TestOf(typeof(CFAirshipClimbVisualsSystem))]
public sealed class CFAirshipClimbVisualsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private async Task Frames(int count)
    {
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < count; i++)
            {
                CEntMan.FrameUpdate(1f / 60f);
            }
        });
    }

    [TestCase(1, true)]
    [TestCase(-1, true)]
    [TestCase(1, false)]
    [TestCase(-1, false)]
    public async Task TimedClimbOnlyTranslatesDeck(int offset, bool aboard)
    {
        var (ship, crate) = await ShipWithPlayer(aboard);
        var zoom = new Vector2(0.75f);
        await Server.WaitPost(() =>
        {
            var hero = Server.PlayerMan.GetSessionById(Pair.Player!.UserId).AttachedEntity!.Value;
            SEntMan.System<SharedContentEyeSystem>().SetZoom(hero, zoom);
        });
        await Pair.RunTicksSync(60);
        await Frames(30);

        EntityUid localCrate = default;
        Vector2 spriteOffset = default, scale = default, eyeOffset = default;
        await Client.WaitAssertion(() =>
        {
            localCrate = CEntMan.GetEntity(SEntMan.GetNetEntity(crate));
            var sprite = CEntMan.GetComponent<SpriteComponent>(localCrate);
            spriteOffset = sprite.Offset;
            scale = sprite.Scale;
            var eye = LocalEye(out _);
            eyeOffset = eye.Offset;
            Assert.That(eye.Eye!.Zoom, Is.EqualTo(zoom));
        });

        bool FloorCovered() => Client.ResolveDependency<IOverlayManager>()
            .GetOverlay<CFAirshipClimbCaptureOverlay>().AnyCovered(MapOf(ship));

        await Climb(ship, offset);
        await Client.WaitAssertion(() =>
        {
            var push = CEntMan.GetComponent<CFAirshipClimbOffsetComponent>(localCrate).WorldPush;
            Assert.That(push.X, Is.Zero.Within(0.0001f));
            Assert.That(push.Y, Is.GreaterThan(0f));
            var sprite = CEntMan.GetComponent<SpriteComponent>(localCrate);
            Assert.That(sprite.Scale, Is.EqualTo(scale));
            Assert.That(sprite.Offset, Is.Not.EqualTo(spriteOffset));
            Assert.That(FloorCovered(), Is.True);

            var eye = LocalEye(out var local);
            Assert.That(eye.Eye!.Zoom, Is.EqualTo(zoom));
            Assert.That(CEntMan.HasComponent<CFAirshipClimbOffsetComponent>(local), Is.EqualTo(aboard));
            var expected = aboard ? eyeOffset + push : eyeOffset;
            Assert.That(Vector2.Distance(eye.Offset, expected), Is.LessThan(0.0001f));
        });

        // An animation can change the sprite's scale independently during the climb.
        var newScale = new Vector2(1.5f);
        await Client.WaitPost(() => CEntMan.System<SpriteSystem>().SetScale(localCrate, newScale));
        await Frames(10);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<SpriteComponent>(localCrate).Scale, Is.EqualTo(newScale)));

        await EndClimb(ship);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<CFAirshipClimbOffsetComponent>(localCrate), Is.False);
            Assert.That(FloorCovered(), Is.False);
            var sprite = CEntMan.GetComponent<SpriteComponent>(localCrate);
            Assert.That(sprite.Scale, Is.EqualTo(newScale));
            Assert.That(sprite.Offset, Is.EqualTo(spriteOffset));
            var eye = LocalEye(out _);
            Assert.That(eye.Eye!.Zoom, Is.EqualTo(zoom));
            Assert.That(eye.Offset, Is.EqualTo(eyeOffset));
        });
    }

    private async Task<(EntityUid Ship, EntityUid Crate)> ShipWithPlayer(bool aboard)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1), avoidStructures: true);
        EntityUid ship = default, crate = default;
        await Server.WaitAssertion(() =>
        {
            var path = new ResPath("/Maps/_CF/Airships/CFTestAirship.yml");
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(arena.MapId, path, out var grid,
                offset: new Vector2(100f, 0f)));
            ship = grid!.Value.Owner;
            crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", new EntityCoordinates(ship, -1.5f, 0.5f));
            var seat = new EntityCoordinates(ship, -2.5f, 5.5f);
            var hero = SEntMan.SpawnAttachedTo("MobHuman", aboard ? seat : arena.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);
        await Frames(5);
        return (ship, crate);
    }

    private EyeComponent LocalEye(out EntityUid local)
    {
        local = Client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
        return CEntMan.GetComponent<EyeComponent>(local);
    }

    private async Task EndClimb(EntityUid ship)
    {
        await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
        await Pair.RunTicksSync(5);
        await Frames(30);
    }

    private MapId MapOf(EntityUid ship)
    {
        return CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(ship))).MapID;
    }

    /// <summary>Starts a climb on the ship, up or down, and runs it halfway.</summary>
    private async Task Climb(EntityUid ship, int offset)
    {
        await Server.WaitPost(() =>
        {
            var timing = Server.ResolveDependency<IGameTiming>();
            var climb = SEntMan.AddComponent<CFAirshipClimbComponent>(ship);
            climb.Offset = offset;
            climb.Duration = TimeSpan.FromSeconds(3);
            climb.EndsAt = timing.CurTime + climb.Duration;
            SEntMan.Dirty(ship, climb);
        });

        await Pair.RunTicksSync(45);
        await Frames(30);
    }
}
