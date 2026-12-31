using Content.Shared.CF.Adventure;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.ZLevels.Core;
using Content.Server.CF.ZLevels.Roof;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// The z-level roof system remembers the roofs it cast on each lower grid (<see cref="CFZLevelCastRoofComponent"/>), so
/// it takes away only those: a roof a site laid itself stays, and a roof whose caster is gone goes. A grid far from
/// the floor above gets no roof at all.
/// </summary>
[TestFixture]
[TestOf(typeof(CFZLevelsRoofSystem))]
public sealed class CFZLevelRoofCastTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private SharedRoofSystem Roofs => SEntMan.System<SharedRoofSystem>();
    private CFZLevelsSystem Levels => SEntMan.System<CFZLevelsSystem>();

    private static readonly Vector2i KeepTile = new(8, 8);

    private Tile Plating => new(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);

    /// <summary>A grid on a level, part of the world, so it casts and keeps roofs.</summary>
    private Entity<MapGridComponent> LevelGrid(MapId map, Vector2 at = default)
    {
        var grid = Maps.CreateGridEntity(map);
        SEntMan.EnsureComponent<CFAnchoredGridComponent>(grid);
        // A grid whose last tile is taken away is deleted, so each keeps one tile out of the way.
        Maps.SetTile(grid, KeepTile, Plating);
        if (at != default)
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, at);
        return grid;
    }

    private Entity<CFZMapNetworkComponent> Combine(EntityUid low, EntityUid high)
    {
        var network = Levels.CreateMapNetwork();
        Assert.That(Levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int> { [low] = 0, [high] = 1 }));
        return network;
    }

    private void Recalculate(EntityUid network)
    {
        SEntMan.EventBus.RaiseEvent(EventSource.Local, new CFZLevelMapNetworkUpdatedEvent(network));
    }

    private bool Rooved(Entity<MapGridComponent> grid, Vector2i index)
    {
        return SEntMan.TryGetComponent<RoofComponent>(grid, out var roof) &&
               Roofs.IsRooved((grid, grid.Comp, roof), index);
    }

    [Test]
    public async Task ARoofLaidBelowSurvivesAHoleAbove()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var t = Vector2i.Zero;
            Maps.SetTile(below, t, Plating);
            Roofs.SetRoof((below, below.Comp, SEntMan.EnsureComponent<RoofComponent>(below)), t, true);

            var network = Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, t, Plating);
            Recalculate(network);
            Maps.SetTile(above, t, Tile.Empty);

            Assert.That(Rooved(below, t), "A roof the site laid itself is not taken away by a hole above.");
        });
    }

    [Test]
    public async Task ACastRoofGoesWhenItsCasterGoes()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var u = Vector2i.Zero;
            Maps.SetTile(below, u, Plating);

            var network = Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, u, Plating);
            Assert.That(Rooved(below, u), "The floor above roofs the tile below it.");

            Maps.SetTile(above, u, Tile.Empty);
            Assert.That(Rooved(below, u), Is.False, "A hole above takes the cast roof away.");

            Maps.SetTile(above, u, Plating);
            Assert.That(Rooved(below, u), "Laid again, it roofs again.");

            SEntMan.DeleteEntity(above);
            Recalculate(network);
            Assert.That(Rooved(below, u), Is.False, "With the grid above gone, its roof goes too.");
        });
    }

    [Test]
    public async Task AFarGridGetsNoRoof()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var near = LevelGrid(lowId);
            Maps.SetTile(near, Vector2i.Zero, Plating);
            var far = LevelGrid(lowId, new Vector2(500, 0));
            Maps.SetTile(far, Vector2i.Zero, Plating);

            var network = Combine(low, high);
            var above = LevelGrid(highId);
            for (var x = -2; x <= 2; x++)
            {
                Maps.SetTile(above, new Vector2i(x, 0), Plating);
            }

            Recalculate(network);
            Assert.That(Rooved(near, Vector2i.Zero), "The near grid is roofed.");
            AssertNothingRoofed(far, "after a recalculation");

            Maps.SetTile(above, new Vector2i(3, 0), Plating);
            AssertNothingRoofed(far, "after a tile change above");
        });
    }

    /// <summary>
    /// A level taken out of its network keeps nothing the levels above cast on it, and keeps a roof its own site laid.
    /// </summary>
    [Test]
    public async Task ALevelLeavingTheNetworkLosesItsCastRoofs()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var cast = Vector2i.Zero;
            var own = new Vector2i(2, 0);
            Maps.SetTile(below, cast, Plating);
            Maps.SetTile(below, own, Plating);
            Roofs.SetRoof((below, below.Comp, SEntMan.EnsureComponent<RoofComponent>(below)), own, true);

            var network = Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, cast, Plating);
            Maps.SetTile(above, own, Plating);
            Assert.That(Rooved(below, cast), "The floor above roofs the tile below it.");

            Assert.That(Levels.TryRemoveMapsFromNetwork(network, new[] { low }));
            Assert.That(Rooved(below, cast), Is.False, "A level that leaves the network loses the roof cast on it.");
            Assert.That(Rooved(below, own), "The roof its own site laid stays.");
        });
    }

    /// <summary>The cast record is saved with its grid, so a saved level can still take its cast roofs back.</summary>
    [Test]
    public async Task TheCastRecordIsSaved()
    {
        await Server.WaitAssertion(() =>
        {
            var serialization = Server.ResolveDependency<ISerializationManager>();
            var cast = new CFZLevelCastRoofComponent();
            cast.Cast.Add(new Vector2i(3, -2));
            cast.Cast.Add(new Vector2i(0, 7));

            var node = serialization.WriteValue(cast, notNullableOverride: true);
            var read = serialization.Read<CFZLevelCastRoofComponent>(node, notNullableOverride: true);
            Assert.That(read.Cast, Is.EquivalentTo(cast.Cast), "The cast tiles come back from a save.");
        });
    }

    /// <summary>
    /// A wall is a roof over its own tile, so a floor above keeps no roof of its own there: a roof is sent to clients
    /// whole each time it changes, and under a hill nearly every tile holds a wall. Dug out, the tile is still dark.
    /// </summary>
    [Test]
    public async Task ATileUnderAWallKeepsNoCastRoofUntilTheWallGoes()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var walled = Vector2i.Zero;
            var open = new Vector2i(1, 0);
            Maps.SetTile(below, walled, Plating);
            Maps.SetTile(below, open, Plating);
            var wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(below, new Vector2(0.5f, 0.5f)));
            Assert.That(SEntMan.GetComponent<TransformComponent>(wall).Anchored, "The wall stands on its tile.");

            Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, walled, Plating);
            Maps.SetTile(above, open, Plating);

            Assert.That(Rooved(below, walled), "The wall roofs its own tile.");
            Assert.That(HasBit(below, walled), Is.False, "No roof is kept where a wall already is one.");
            Assert.That(HasBit(below, open), "The open tile beside it keeps the cast roof.");

            SEntMan.DeleteEntity(wall);
            Assert.That(HasBit(below, walled), "With the wall dug out, the floor above roofs the tile.");
            Assert.That(Cast(below).Contains(walled), "It is a cast roof, so it goes when its caster goes.");

            Maps.SetTile(above, walled, Tile.Empty);
            Assert.That(Rooved(below, walled), Is.False, "A hole above then opens it to the sky.");
        });
    }

    /// <summary>A wall built under a floor takes the cast roof's place, and gives it back when it is torn down.</summary>
    [Test]
    public async Task AWallBuiltUnderAFloorTakesTheCastRoofsPlace()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var t = Vector2i.Zero;
            Maps.SetTile(below, t, Plating);

            Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, t, Plating);
            Assert.That(HasBit(below, t), "The floor above roofs the open tile.");

            var wall = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(below, new Vector2(0.5f, 0.5f)));
            Assert.That(HasBit(below, t), Is.False, "The wall takes the cast roof's place.");
            Assert.That(Cast(below).Contains(t), Is.False);
            Assert.That(Rooved(below, t), "The tile is still roofed, by the wall.");

            SEntMan.DeleteEntity(wall);
            Assert.That(HasBit(below, t), "Torn down, the floor above roofs the tile again.");
        });
    }

    /// <summary>A wall in the open leaves no roof behind it, and a roof a site laid itself is left alone.</summary>
    [Test]
    public async Task AWallUnderTheSkyLeavesNoRoofAndASitesOwnRoofStays()
    {
        await Server.WaitAssertion(() =>
        {
            var low = Maps.CreateMap(out var lowId);
            var high = Maps.CreateMap(out var highId);
            var below = LevelGrid(lowId);
            var sky = Vector2i.Zero;
            var own = new Vector2i(2, 0);
            Maps.SetTile(below, sky, Plating);
            Maps.SetTile(below, own, Plating);
            Roofs.SetRoof((below, below.Comp, SEntMan.EnsureComponent<RoofComponent>(below)), own, true);

            Combine(low, high);
            var above = LevelGrid(highId);
            Maps.SetTile(above, own, Plating);

            var open = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(below, new Vector2(0.5f, 0.5f)));
            SEntMan.DeleteEntity(open);
            Assert.That(Rooved(below, sky), Is.False, "Nothing is above it, so no roof is left where the wall stood.");

            var inside = SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(below, new Vector2(2.5f, 0.5f)));
            Assert.That(HasBit(below, own), "A wall does not take away a roof the site laid itself.");
            SEntMan.DeleteEntity(inside);
            Assert.That(HasBit(below, own));
            Assert.That(Cast(below).Contains(own), Is.False, "And it does not become a cast roof.");
        });
    }

    private bool HasBit(EntityUid grid, Vector2i index)
    {
        if (!SEntMan.TryGetComponent<RoofComponent>(grid, out var roof))
            return false;

        var origin = SharedMapSystem.GetChunkIndices(index, RoofComponent.ChunkSize);
        if (!roof.Data.TryGetValue(origin, out var mask))
            return false;

        var relative = SharedMapSystem.GetChunkRelative(index, RoofComponent.ChunkSize);
        return (mask & ((ulong) 1 << (relative.X + relative.Y * RoofComponent.ChunkSize))) != 0;
    }

    private HashSet<Vector2i> Cast(EntityUid grid)
    {
        return SEntMan.TryGetComponent<CFZLevelCastRoofComponent>(grid, out var cast) ? cast.Cast : new HashSet<Vector2i>();
    }

    private void AssertNothingRoofed(EntityUid grid, string when)
    {
        if (!SEntMan.TryGetComponent<RoofComponent>(grid, out var roof))
            return;

        Assert.That(roof.Data.Values.All(bits => bits == 0), $"A grid 500 tiles away has nothing roofed {when}.");
    }
}
