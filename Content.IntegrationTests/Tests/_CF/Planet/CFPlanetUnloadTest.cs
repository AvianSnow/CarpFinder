using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Planet;
using Content.Shared.CF.Party;
using Content.Shared.CF.Planet;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// A region of the planet below that nobody is near and no player has set foot in is taken away, and built again
/// from its seed when someone comes back. Where a player has stood, nothing is taken away.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFPlanetUnloadTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly Vector2 Far = new(400, 400);

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    private async Task<Entity<CFPlanetBelowComponent>> MakePlanet(int seed, Action<CFPlanetBelowComponent> setup = null)
    {
        Entity<CFPlanetBelowComponent> planet = default;
        await Server.WaitPost(() =>
        {
            var top = Maps.CreateMap(out _);
            var holder = SEntMan.Spawn();
            var comp = SEntMan.AddComponent<CFPlanetBelowComponent>(holder);

            // Nothing goes by itself unless the test says so.
            comp.Unloads = false;
            setup?.Invoke(comp);
            planet = (holder, comp);
            Planets.Begin(planet, top, Vector2.Zero, seed);
        });

        return planet;
    }

    private async Task Built(Entity<CFPlanetBelowComponent> planet)
    {
        for (var i = 0; i < 4000; i++)
        {
            var busy = false;
            await Server.WaitPost(() => busy = Planets.Busy(planet.Comp));
            if (!busy)
                return;

            await Pair.RunTicksSync(5);
        }

        Assert.Fail("The planet was still being built.");
    }

    private static Vector2i RegionAt(CFPlanetBelowComponent comp, Vector2 world)
    {
        var tile = new Vector2i((int) MathF.Floor(world.X), (int) MathF.Floor(world.Y));
        return CFPlanetRules.RegionOf(tile - comp.Centre, comp.RegionSize);
    }

    /// <summary>The kind of ground on every laid tile of a region.</summary>
    private Dictionary<Vector2i, int> Ground(Entity<CFPlanetBelowComponent> planet, Vector2i region)
    {
        var surface = planet.Comp.SurfaceMap!.Value;
        var grid = SEntMan.GetComponent<MapGridComponent>(surface);
        var box = Planets.BoxOf(planet.Comp, region);
        var ground = new Dictionary<Vector2i, int>();
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var index = new Vector2i(x, y);
                if (Maps.TryGetTileRef(surface, grid, index, out var tile) && !tile.Tile.IsEmpty)
                    ground[index] = tile.Tile.TypeId;
            }
        }

        return ground;
    }

    /// <summary>How many grids of hill and tree crown stand over a region.</summary>
    private int Cells(Entity<CFPlanetBelowComponent> planet, Vector2i region)
    {
        var box = Planets.BoxOf(planet.Comp, region);
        return planet.Comp.Cells.Keys.Count(key =>
        {
            var origin = CFPlanetBelowSystem.CellOrigin(planet.Comp, key.Cell);
            return origin.X >= box.Left && origin.X < box.Right && origin.Y >= box.Bottom && origin.Y < box.Top;
        });
    }

    /// <summary>Everything standing straight on the surface inside a region.</summary>
    private List<EntityUid> Standing(Entity<CFPlanetBelowComponent> planet, Vector2i region)
    {
        var surface = planet.Comp.SurfaceMap!.Value;
        var box = Planets.BoxOf(planet.Comp, region);
        var found = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<TransformComponent>();
        while (query.MoveNext(out var uid, out var xform))
        {
            if (xform.ParentUid != surface)
                continue;

            var at = xform.LocalPosition;
            if (at.X >= box.Left && at.X < box.Right && at.Y >= box.Bottom && at.Y < box.Top)
                found.Add(uid);
        }

        return found;
    }

    private async Task TakeAway(Entity<CFPlanetBelowComponent> planet, Vector2i region)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Planets.BeginUnload(planet, region), "The region can be taken away.");
            var surface = planet.Comp.SurfaceMap!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(surface);
            var steps = 0;
            while (!Planets.Unwork(planet, (surface, grid)))
            {
                Assert.That(++steps, Is.LessThan(2000), "Taking a region away ends.");
            }
        });

        await Pair.RunTicksSync(5);
    }

    [Test]
    public async Task ARegionTakenAwayComesBackAsItWas()
    {
        var planet = await MakePlanet(21);
        await Server.WaitPost(() => Planets.Queue(planet, Far));
        await Built(planet);

        var region = RegionAt(planet.Comp, Far);
        var home = RegionAt(planet.Comp, Vector2.Zero);
        Dictionary<Vector2i, int> before = null;
        var cells = 0;
        var homeTiles = 0;
        await Server.WaitAssertion(() =>
        {
            before = Ground(planet, region);
            cells = Cells(planet, region);
            homeTiles = Ground(planet, home).Count;
            Assert.That(before, Is.Not.Empty, "The far region was laid.");
            Assert.That(cells, Is.GreaterThan(0), "It has hills or trees on the levels above.");
            Assert.That(Standing(planet, region), Is.Not.Empty, "Things grow on it.");
        });

        await TakeAway(planet, region);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Ground(planet, region), Is.Empty, "Its ground is gone.");
                Assert.That(Cells(planet, region), Is.Zero, "So are its hills and crowns.");
                Assert.That(Standing(planet, region), Is.Empty, "And everything that stood on it.");
                Assert.That(planet.Comp.Started, Does.Not.Contain(region), "It is no longer begun.");
                Assert.That(Ground(planet, home), Has.Count.EqualTo(homeTiles), "The ground under the station is untouched.");
                Assert.That(planet.Comp.Cells.Values.All(SEntMan.EntityExists), "No grid that is still listed was deleted.");
            });
        });

        await Server.WaitPost(() => Planets.Queue(planet, Far));
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            var after = Ground(planet, region);
            Assert.Multiple(() =>
            {
                Assert.That(after, Has.Count.EqualTo(before.Count), "As much ground is laid again.");
                Assert.That(after.All(tile => before.TryGetValue(tile.Key, out var kind) && kind == tile.Value),
                    "And it is the same ground.");
                Assert.That(Cells(planet, region), Is.EqualTo(cells), "With the same hills and trees over it.");
            });
        });
    }

    [Test]
    public async Task TheRegionsUnderTheStationStay()
    {
        var planet = await MakePlanet(22);
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(planet.Comp.Started, Is.Not.Empty);
            foreach (var region in planet.Comp.Started.ToList())
            {
                Assert.That(Planets.MayUnload(planet.Comp, region), Is.False, $"Region {region} is where a faller lands.");
                Assert.That(Planets.BeginUnload(planet, region), Is.False);
            }
        });
    }

    /// <summary>
    /// With nobody about, a far region goes after its wait. One where a player's character lies, dead or alive, stays.
    /// </summary>
    [Test]
    public async Task OnlyARegionNobodyIsNearGoes()
    {
        var planet = await MakePlanet(23, comp =>
        {
            comp.Unloads = true;
            comp.UnloadAfter = TimeSpan.FromSeconds(1);
        });

        var kept = new Vector2(-400, -400);
        await Server.WaitPost(() =>
        {
            Planets.Queue(planet, Far);
            Planets.Queue(planet, kept);

            var body = SEntMan.SpawnEntity(null, new EntityCoordinates(planet.Comp.SurfaceMap!.Value, kept));
            SEntMan.AddComponent<CFPlayerCharacterComponent>(body);
        });

        // Two looks ten seconds apart, the wait, and the steps of taking it away.
        for (var i = 0; i < 300; i++)
        {
            var gone = false;
            await Server.WaitPost(() => gone = !planet.Comp.Started.Contains(RegionAt(planet.Comp, Far)) && !Planets.Busy(planet.Comp));
            if (gone && i > 0)
                break;

            await Pair.RunTicksSync(10);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(planet.Comp.Started, Does.Not.Contain(RegionAt(planet.Comp, Far)), "The region nobody was near went.");
                Assert.That(planet.Comp.Started, Does.Contain(RegionAt(planet.Comp, kept)), "The one with a body in it stayed.");
                Assert.That(planet.Comp.Started, Does.Contain(RegionAt(planet.Comp, Vector2.Zero)), "And so did the ground under the station.");
            });
        });
    }

    /// <summary>
    /// A region a player has stood in stays for the round, with nobody left near it, so what was built and left there
    /// is still there. One an airship only flew over goes.
    /// </summary>
    [Test]
    public async Task ARegionAPlayerHasStoodInStays()
    {
        var planet = await MakePlanet(24, comp =>
        {
            comp.Unloads = true;
            comp.UnloadAfter = TimeSpan.FromSeconds(1);
        });

        var walked = new Vector2(-400, -400);
        EntityUid body = default;
        EntityUid left = default;
        await Server.WaitPost(() =>
        {
            Planets.Queue(planet, Far);
            Planets.Queue(planet, walked);
        });
        await Built(planet);

        await Server.WaitAssertion(() =>
        {
            var surface = planet.Comp.SurfaceMap!.Value;

            // Someone stands there, sets a thing down, and is gone again.
            body = SEntMan.SpawnEntity(null, new EntityCoordinates(surface, walked));
            Assert.That(Planets.NoteStanding(planet, body), "Standing on the ground counts.");
            left = SEntMan.SpawnEntity(null, new EntityCoordinates(surface, walked + new Vector2(1, 0)));
            SEntMan.DeleteEntity(body);

            // Someone in the air over the other region, on no ground at all, has not set foot in it.
            var flier = SEntMan.SpawnEntity(null, new EntityCoordinates(planet.Comp.LevelMaps[^1], Far));
            Assert.That(Planets.NoteStanding(planet, flier), Is.False, "Being over the ground does not.");
            SEntMan.DeleteEntity(flier);

            Assert.That(planet.Comp.Walked, Does.Contain(RegionAt(planet.Comp, walked)));
            Assert.That(planet.Comp.Walked, Does.Not.Contain(RegionAt(planet.Comp, Far)));
            Assert.That(Planets.MayUnload(planet.Comp, RegionAt(planet.Comp, walked)), Is.False);
        });

        for (var i = 0; i < 300; i++)
        {
            var gone = false;
            await Server.WaitPost(() => gone = !planet.Comp.Started.Contains(RegionAt(planet.Comp, Far)) && !Planets.Busy(planet.Comp));
            if (gone)
                break;

            await Pair.RunTicksSync(10);
        }

        // Long enough that the walked region would have gone too, were it going.
        await Pair.RunTicksSync(400);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(planet.Comp.Started, Does.Not.Contain(RegionAt(planet.Comp, Far)), "The region only flown over went.");
                Assert.That(planet.Comp.Started, Does.Contain(RegionAt(planet.Comp, walked)), "The one someone stood in stayed.");
                Assert.That(SEntMan.EntityExists(left), "And so did what was left there.");
                Assert.That(Ground(planet, RegionAt(planet.Comp, walked)), Is.Not.Empty);
            });
        });
    }
}
