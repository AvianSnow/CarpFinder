using Content.Client.CF.Airship;
using Content.IntegrationTests.Tests.CF.Adventure;
using Content.Shared.CF.Airship;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Content.Shared.CF.Adventure;
using Content.Shared.Maps;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Airship;

/// <summary>
/// A climbing airship is drawn scaled on the client, with everything on it scaled and pushed out from its middle so
/// it keeps its place on the drawn deck, and is drawn as before once the climb is over.
/// </summary>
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

    [Test]
    public async Task AClimbingShipIsDrawnLargerAndThenAsBefore()
    {
        EntityUid ship = default, crate = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            ship = grid.Owner;
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                }
            }

            var hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(2, 0)));
        });

        await Pair.RunTicksSync(30);
        await Frames(5);

        EntityUid local = default;
        Vector2 baseScale = default, baseOffset = default;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var found));
            local = found!.Value;
            var sprite = CEntMan.GetComponent<SpriteComponent>(local);
            baseScale = sprite.Scale;
            baseOffset = sprite.Offset;
        });

        await Server.WaitPost(() =>
        {
            var timing = Server.ResolveDependency<IGameTiming>();
            var climb = SEntMan.AddComponent<CFAirshipClimbComponent>(ship);
            climb.Offset = 1;
            climb.Duration = TimeSpan.FromSeconds(3);
            climb.EndsAt = timing.CurTime + climb.Duration;
            SEntMan.Dirty(ship, climb);
        });

        await Pair.RunTicksSync(45);
        await Frames(30);

        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(local);
            Assert.That(sprite.Scale.X, Is.GreaterThan(baseScale.X), "Halfway up the crate is drawn larger.");
            Assert.That(sprite.Scale.Y, Is.GreaterThan(baseScale.Y));
            Assert.That(sprite.Offset.X, Is.GreaterThan(baseOffset.X), "And pushed east, out from the middle.");
        });

        await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
        await Pair.RunTicksSync(5);
        await Frames(30);

        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(local);
            Assert.That(sprite.Scale.X, Is.EqualTo(baseScale.X).Within(0.0001f), "Over, it is its own size again.");
            Assert.That(sprite.Scale.Y, Is.EqualTo(baseScale.Y).Within(0.0001f));
            Assert.That(sprite.Offset.X, Is.EqualTo(baseOffset.X).Within(0.0001f), "And back in its place.");
            Assert.That(sprite.Offset.Y, Is.EqualTo(baseOffset.Y).Within(0.0001f));
            Assert.That(CEntMan.HasComponent<CFAirshipClimbScaledComponent>(local), Is.False);
        });
    }

    /// <summary>
    /// Through a climb the marker stays on what it scaled, the camera of a player off the ship's middle is pushed with
    /// their body, and a scale another system sets meanwhile (a body's size, a thrown item landing) is what the sprite
    /// keeps when the climb is over.
    /// </summary>
    [Test]
    public async Task TheClimbKeepsItsMarkerFollowsTheCameraAndHonoursAScaleSetMeanwhile()
    {
        EntityUid ship = default, crate = default, hero = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            ship = grid.Owner;
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                }
            }

            hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(3, 0)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(-2, 0)));
        });

        await Pair.RunTicksSync(30);
        await Frames(5);

        await Server.WaitPost(() =>
        {
            var timing = Server.ResolveDependency<IGameTiming>();
            var climb = SEntMan.AddComponent<CFAirshipClimbComponent>(ship);
            climb.Offset = 1;
            climb.Duration = TimeSpan.FromSeconds(3);
            climb.EndsAt = timing.CurTime + climb.Duration;
            SEntMan.Dirty(ship, climb);
        });

        await Pair.RunTicksSync(45);
        await Frames(10);

        EntityUid localCrate = default, localHero = default;
        CFAirshipClimbScaledComponent marker = default!;
        var setScale = new Vector2(1.5f, 1.5f);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var c));
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(hero), out var h));
            localCrate = c!.Value;
            localHero = h!.Value;
            marker = CEntMan.GetComponent<CFAirshipClimbScaledComponent>(localCrate);
            Assert.That(CEntMan.GetComponent<EyeComponent>(localHero).Offset.X, Is.GreaterThan(0.01f),
                "The camera follows the body pushed east, off the ship's middle.");

            // Another system sets the crate's scale outright in the middle of the climb.
            CEntMan.System<SpriteSystem>().SetScale(localCrate, setScale);
        });

        await Frames(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<CFAirshipClimbScaledComponent>(localCrate), Is.SameAs(marker),
                "The marker is kept frame to frame, not taken off and put back.");
            Assert.That(CEntMan.GetComponent<EyeComponent>(localHero).Offset.X, Is.GreaterThan(0.01f));
        });

        await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
        await Pair.RunTicksSync(5);
        await Frames(10);

        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(localCrate);
            Assert.That(sprite.Scale.X, Is.EqualTo(setScale.X).Within(0.0001f),
                "The scale set during the climb is the one it keeps.");
        });
    }

    /// <summary>
    /// The player's setting chooses how a sinking ship is drawn: on, it shrinks below its own size (what lies under it
    /// painted over its floor); off, it shrinks from large back to its size and never below.
    /// </summary>
    [Test]
    public async Task TheSettingChoosesHowASinkingShipIsDrawn()
    {
        EntityUid ship = default, crate = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            ship = grid.Owner;
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                }
            }

            var hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(2, 0)));
        });

        await Pair.RunTicksSync(30);
        await Frames(5);

        var config = Client.ResolveDependency<IConfigurationManager>();
        var before = config.GetCVar(CFCVars.AirshipShrinkInPlace);
        try
        {
            EntityUid local = default;
            Vector2 baseScale = default;
            await Client.WaitPost(() =>
            {
                Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var found));
                local = found!.Value;
                baseScale = CEntMan.GetComponent<SpriteComponent>(local).Scale;
                config.SetCVar(CFCVars.AirshipShrinkInPlace, true);
            });

            await Sink(ship);
            await Client.WaitAssertion(() => Assert.That(CEntMan.GetComponent<SpriteComponent>(local).Scale.X,
                Is.LessThan(baseScale.X), "With the setting on, the sinking ship is drawn below its own size."));

            await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
            await Pair.RunTicksSync(5);
            await Frames(30);
            await Client.WaitPost(() => config.SetCVar(CFCVars.AirshipShrinkInPlace, false));

            await Sink(ship);
            await Client.WaitAssertion(() => Assert.That(CEntMan.GetComponent<SpriteComponent>(local).Scale.X,
                Is.GreaterThan(baseScale.X), "With it off, it shrinks from large and is never drawn below its size."));

            await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
            await Pair.RunTicksSync(5);
            await Frames(30);
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(CFCVars.AirshipShrinkInPlace, before));
        }
    }

    [Test]
    public async Task WithTheSettingOnARisingShipCoversItsRealFloor()
    {
        EntityUid ship = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            ship = grid.Owner;
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = -2; x <= 2; x++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), new Tile(plating.TileId));
            }

            var hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);
        await Frames(5);

        var config = Client.ResolveDependency<IConfigurationManager>();
        var capture = Client.ResolveDependency<IOverlayManager>().GetOverlay<CFAirshipClimbCaptureOverlay>();
        var before = config.GetCVar(CFCVars.AirshipShrinkInPlace);
        try
        {
            await Client.WaitPost(() => config.SetCVar(CFCVars.AirshipShrinkInPlace, true));
            await Climb(ship, 1);
            await Client.WaitAssertion(() => Assert.That(capture.AnyCovered(MapOf(ship)), Is.True,
                "Grown, a ship with notches would show its real floor in them: it is covered too."));

            await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
            await Pair.RunTicksSync(5);
            await Frames(30);
            await Client.WaitPost(() => config.SetCVar(CFCVars.AirshipShrinkInPlace, false));

            await Climb(ship, 1);
            await Client.WaitAssertion(() => Assert.That(capture.AnyCovered(MapOf(ship)), Is.False,
                "With the setting off nothing is copied or covered."));

            await Server.WaitPost(() => SEntMan.RemoveComponent<CFAirshipClimbComponent>(ship));
            await Pair.RunTicksSync(5);
            await Frames(30);
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(CFCVars.AirshipShrinkInPlace, before));
        }
    }

    /// <summary>A five-by-five ship with a crate on it, and the player aboard or standing on a grid of their own beside it.</summary>
    private async Task<(EntityUid Ship, EntityUid Crate)> ShipWithPlayer(bool aboard)
    {
        EntityUid ship = default, crate = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            ship = grid.Owner;
            var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
                }
            }

            crate = SEntMan.SpawnAtPosition("CFSmallWoodenCrate", maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(2, 0)));

            var stand = grid;
            if (!aboard)
            {
                stand = maps.CreateGridEntity(mapId);
                SEntMan.System<SharedTransformSystem>().SetWorldPosition(stand.Owner, new Vector2(20f, 0f));
                maps.SetTile(stand.Owner, stand.Comp, Vector2i.Zero, new Tile(plating.TileId));
            }

            var hero = SEntMan.SpawnAtPosition("MobHuman", maps.GridTileToLocal(stand.Owner, stand.Comp, Vector2i.Zero));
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

    [Test]
    public async Task ACrewSeesTheWorldScaleRoundItsShip()
    {
        var (ship, _) = await ShipWithPlayer(aboard: true);
        var chosen = Vector2.Zero;
        await Client.WaitPost(() => chosen = LocalEye(out _).Zoom);

        await Climb(ship, 1);
        await Client.WaitAssertion(() =>
        {
            var eye = LocalEye(out var local);
            var factor = CEntMan.GetComponent<CFAirshipClimbScaledComponent>(local).Factor;
            Assert.Multiple(() =>
            {
                Assert.That(factor, Is.GreaterThan(1f), "The ship is drawn larger as it rises.");
                Assert.That(eye.Eye!.Zoom.X, Is.EqualTo(chosen.X * factor).Within(0.0001f),
                    "Aboard, the camera draws everything at the ship's scale the other way, so the ship looks as ever and the world shrinks away.");
                Assert.That(eye.Zoom, Is.EqualTo(chosen), "The player's own zoom is not touched.");
            });
        });

        await EndClimb(ship);
        await Client.WaitAssertion(() =>
        {
            var eye = LocalEye(out _);
            Assert.That(eye.Eye!.Zoom, Is.EqualTo(eye.Zoom), "Once the climb is over the camera is as before.");
        });
    }

    [Test]
    public async Task AnOnlookerSeesTheShipScaleAndTheWorldStay()
    {
        var (ship, crate) = await ShipWithPlayer(aboard: false);
        EntityUid local = default;
        var baseScale = Vector2.Zero;
        await Client.WaitPost(() =>
        {
            Assert.That(CEntMan.TryGetEntity(SEntMan.GetNetEntity(crate), out var found));
            local = found!.Value;
            baseScale = CEntMan.GetComponent<SpriteComponent>(local).Scale;
        });

        await Climb(ship, 1);
        await Client.WaitAssertion(() =>
        {
            var eye = LocalEye(out _);
            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.GetComponent<SpriteComponent>(local).Scale.X, Is.GreaterThan(baseScale.X),
                    "From outside, the ship is seen growing as it rises.");
                Assert.That(eye.Eye!.Zoom, Is.EqualTo(eye.Zoom), "Someone not aboard sees the world as ever.");
            });
        });

        await EndClimb(ship);
    }

    [Test]
    public async Task TheCrewsOwnZoomIsKept()
    {
        var (ship, _) = await ShipWithPlayer(aboard: true);
        await Server.WaitPost(() =>
        {
            var hero = Server.PlayerMan.GetSessionById(Pair.Player!.UserId).AttachedEntity!.Value;
            SEntMan.System<SharedContentEyeSystem>().SetZoom(hero, new Vector2(0.75f));
        });
        await Pair.RunTicksSync(60);
        await Frames(30);

        var chosen = Vector2.Zero;
        await Client.WaitPost(() => chosen = LocalEye(out _).Zoom);
        Assert.That(chosen.X, Is.EqualTo(0.75f).Within(0.01f), "The player zoomed in before the climb.");

        await Climb(ship, 1);
        await Client.WaitAssertion(() =>
        {
            var eye = LocalEye(out var local);
            var factor = CEntMan.GetComponent<CFAirshipClimbScaledComponent>(local).Factor;
            Assert.That(eye.Eye!.Zoom.X, Is.EqualTo(chosen.X * factor).Within(0.0001f),
                "The climb scales the zoom the player chose, not the default.");
        });

        await EndClimb(ship);
        await Client.WaitAssertion(() =>
        {
            var eye = LocalEye(out _);
            Assert.Multiple(() =>
            {
                Assert.That(eye.Zoom.X, Is.EqualTo(chosen.X).Within(0.0001f), "The player's zoom is as they left it.");
                Assert.That(eye.Eye!.Zoom, Is.EqualTo(eye.Zoom));
            });
        });
    }

    private MapId MapOf(EntityUid ship)
    {
        return CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(ship))).MapID;
    }

    /// <summary>Starts a sinking climb on the ship and runs it halfway.</summary>
    private Task Sink(EntityUid ship) => Climb(ship, -1);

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
