using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Planet;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Planet;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>Each adventure's world has the layers its <c>world</c> block asks for: sky, <c>above</c>, ground, <c>below</c>.</summary>
[TestFixture]
[TestOf(typeof(CFPlanetBelowSystem))]
public sealed class CFVoyageLayersTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private CFPlanetBelowSystem Planets => SEntMan.System<CFPlanetBelowSystem>();

    [Test]
    public async Task EveryWorldHasItsOwnLayers()
    {
        var adventures = SProtoMan.EnumeratePrototypes<CFAdventurePrototype>()
            .Where(a => a.World != null && a.Planet != null)
            .Select(a => a.ID)
            .OrderBy(id => id)
            .ToList();
        Assert.That(adventures, Is.Not.Empty);

        foreach (var id in adventures)
        {
            System.Threading.Tasks.Task<CFPlanet?> job = default!;
            CFVoyageWorld world = default!;
            await Server.WaitPost(() =>
            {
                var adventure = SProtoMan.Index<CFAdventurePrototype>(id);
                world = adventure.World!;
                job = Planets.BuildVoyage(adventure, SProtoMan.Index(adventure.Planet!.Value), 4, 7);
            });

            for (var i = 0; i < 2000 && !job.IsCompleted; i++)
                await Pair.RunTicksSync(5);

            var built = await job;
            Assert.That(built, Is.Not.Null, $"{id} built its world.");
            var planet = built!.Value;

            await Server.WaitAssertion(() =>
            {
                var comp = SEntMan.GetComponent<CFPlanetBelowComponent>(planet.Map);
                var network = SEntMan.GetComponent<CFZMapNetworkComponent>(comp.Network!.Value);
                Assert.Multiple(() =>
                {
                    Assert.That(network.ZLevelByEntity, Has.Count.EqualTo(1 + world.Above + 1 + world.Below),
                        $"{id}: sky, {world.Above} above, the ground, {world.Below} below.");
                    Assert.That(comp.LevelMaps, Has.Count.EqualTo(world.Above), $"{id}'s levels of grids.");
                    Assert.That(comp.DeepMaps, Has.Count.EqualTo(world.Below), $"{id}'s deep maps.");
                    Assert.That(comp.SurfaceDepth, Is.EqualTo(-(world.Above + 1)), $"{id}'s ground.");
                    Assert.That(world.Floors, Is.LessThanOrEqualTo(world.Below), $"{id}'s floors fit under the ground.");
                });
            });
        }
    }

    [Test]
    public void TheTableIsAsDesigned()
    {
        var table = new Dictionary<string, (int Above, int Below, int Floors)>
        {
            ["AbandonedHamlet"] = (3, 1, 0),
            ["SnowboundVillage"] = (4, 1, 0),
            ["GoblinCellars"] = (1, 1, 0),
            ["BarrowOfTheNameless"] = (1, 2, 2),
            ["HobgoblinHold"] = (1, 2, 2),
            ["FrozenOssuary"] = (1, 3, 3),
            ["OvergrownHollow"] = (1, 1, 1),
            ["MeadowWarren"] = (1, 1, 1),
            ["FrostbittenDen"] = (2, 1, 1),
            ["IceboundCaverns"] = (2, 1, 1),
            ["SunscorchedPit"] = (2, 1, 1),
            ["Wolfwood"] = (2, 0, 0),
            ["PinewoodRidges"] = (3, 0, 0),
            ["DragonsDescent"] = (4, 3, 0),
        };

        Assert.Multiple(() =>
        {
            foreach (var (id, want) in table)
            {
                var world = SProtoMan.Index<CFAdventurePrototype>(id).World;
                Assert.That(world, Is.Not.Null, id);
                Assert.That((world!.Above, world.Below, world.Floors), Is.EqualTo(want), id);
            }
        });
    }
}
