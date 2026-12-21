using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.Gathering;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Gathering;

/// <summary>
/// A floor breaks a stage at a time under a tool: a wooden floor into its planks with an axe, roof tiles into planks
/// with a pick, planks into a hole where there is floor below and into the foundation where there is none. A tile
/// that holds a stair is never broken.
/// </summary>
[TestFixture]
[TestOf(typeof(CFFloorWorkSystem))]
public sealed class CFFloorWorkTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Wood = "CFFloorRedWoodPlanks";
    private const string Planks = "CFFloorPlanks";
    private const string Roof = "CFRoofRed";
    private const string Foundation = "CFFloorFoundation";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFloorWorkTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore

- type: floorBreak
  id: CFFloorWorkTestLattice
  tiles: [ Lattice ]
  kind: Chop
  hits: 1
";

    private MapId _low;
    private MapId _high;
    private Entity<MapGridComponent> _lowGrid;
    private Entity<MapGridComponent> _highGrid;

    private CFFloorWorkSystem Work => SEntMan.System<CFFloorWorkSystem>();
    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();
    private ITileDefinitionManager Tiles => Server.ResolveDependency<ITileDefinitionManager>();

    /// <summary>
    /// A wooden floor over a plated one, as two levels of one stack. With <paramref name="below"/> false the upper
    /// floor is alone, on a map with no level under it.
    /// </summary>
    private async Task Floors(bool below = true)
    {
        await Server.WaitPost(() =>
        {
            Maps.CreateMap(out _high);
            _highGrid = Maps.CreateGridEntity(_high);
            if (below)
            {
                Maps.CreateMap(out _low);
                _lowGrid = Maps.CreateGridEntity(_low);
            }

            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                {
                    Maps.SetTile(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y), new Tile(Tiles[Wood].TileId));

                    // The floor below stops short, so the upper floor's far column hangs over nothing.
                    if (below && x < 4)
                        Maps.SetTile(_lowGrid.Owner, _lowGrid.Comp, new Vector2i(x, y), new Tile(Tiles["Plating"].TileId));
                }
            }

            if (!below)
                return;

            var levels = SEntMan.System<CFZLevelsSystem>();
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int>
            {
                [Maps.GetMapOrInvalid(_low)] = 0,
                [Maps.GetMapOrInvalid(_high)] = 1,
            }));
        });
    }

    private void Set(int x, int y, string tile)
    {
        Maps.SetTile(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y), new Tile(Tiles[tile].TileId));
    }

    /// <summary>The id of the tile there, or null where there is none.</summary>
    private string At(int x, int y)
    {
        var tile = Maps.GetTileRef(_highGrid.Owner, _highGrid.Comp, new Vector2i(x, y)).Tile;
        return tile.IsEmpty ? null : Tiles[tile.TypeId].ID;
    }

    private EntityUid Tool(string proto)
    {
        return SEntMan.SpawnAtPosition(proto, Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(-3, -3)));
    }

    private CFFloorSwing Swing(EntityUid tool, int x, int y) => Work.Swing(_highGrid.Owner, new Vector2i(x, y), tool);

    [Test]
    public async Task ThreeSwingsTurnWoodToPlanks()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            var pick = Tool("CFPick");
            Assert.That(Swing(pick, 0, 0), Is.EqualTo(CFFloorSwing.Nothing), "A pick does not chop a wooden floor.");

            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Counted));
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Counted));
            Assert.That(At(0, 0), Is.EqualTo(Wood), "Two swings are not enough.");
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Broke));
            Assert.That(At(0, 0), Is.EqualTo(Planks), "The third leaves the planks.");
            Assert.That(At(1, 0), Is.EqualTo(Wood), "No other tile is touched.");

            // A battle axe chops as well.
            var battle = Tool("CFBattleAxe");
            Swing(battle, 2, 0);
            Swing(battle, 2, 0);
            Swing(battle, 2, 0);
            Assert.That(At(2, 0), Is.EqualTo(Planks));
        });
    }

    [Test]
    public async Task PlanksOverAFloorBecomeAHole()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(0, 0, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(0, 0)), "There is floor straight below.");
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Counted));
            Assert.That(At(0, 0), Is.EqualTo(Planks));
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Broke));
            Assert.That(At(0, 0), Is.Null, "Two swings open a hole.");
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Nothing), "Nothing is left to chop.");
        });
    }

    [Test]
    public async Task PlanksOverNothingBecomeFoundation()
    {
        // On a map with no level under it.
        await Floors(below: false);
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(0, 0, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(0, 0)), Is.False);
            Swing(axe, 0, 0);
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Broke));
            Assert.That(At(0, 0), Is.EqualTo(Foundation), "No hole is opened into nothing.");
        });
    }

    [Test]
    public async Task PlanksOverAGapBelowBecomeFoundation()
    {
        // With a level below, but no floor on it at that spot.
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(4, 0, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(4, 0)), Is.False, "Nothing lies under the far column.");
            Swing(axe, 4, 0);
            Swing(axe, 4, 0);
            Assert.That(At(4, 0), Is.EqualTo(Foundation));
        });
    }

    [Test]
    public async Task PlanksOverAWallBelowBecomeFoundation()
    {
        // A hole there would drop whoever stepped in onto the top of a wall.
        await Floors();
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAtPosition("CFWallStone", Maps.GridTileToLocal(_lowGrid.Owner, _lowGrid.Comp, new Vector2i(2, 2)));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(2, 2, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(2, 2)), Is.False, "A wall stands under it.");
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(1, 2)), "Beside the wall the room below is open.");
            Swing(axe, 2, 2);
            Swing(axe, 2, 2);
            Assert.That(At(2, 2), Is.EqualTo(Foundation));
        });
    }

    [Test]
    public async Task OnBiomeGroundThePlanksComeOffToTheFoundation()
    {
        // A map with a biome (an old planet, the earth under a village) grows its own tiles back and lets nothing fall
        // through it but where a site dug: no hole there.
        await Floors();
        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent<Content.Shared.Parallax.Biomes.BiomeComponent>(_highGrid.Owner);
            var axe = Tool("CFHatchet");
            Set(0, 0, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(0, 0)), Is.False);
            Swing(axe, 0, 0);
            Swing(axe, 0, 0);
            Assert.That(At(0, 0), Is.EqualTo(Foundation));
        });
    }

    [Test]
    public async Task OnAGridOverBiomeEarthNoHoleIsOpened()
    {
        // A crypt floor is a grid on a map filled with earth by a biome. Nothing falls there but through a dug hole,
        // so a chopped hole would be one nobody falls through.
        await Floors();
        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent<Content.Shared.Parallax.Biomes.BiomeComponent>(Maps.GetMapOrInvalid(_high));
            var axe = Tool("CFHatchet");
            Set(0, 0, Planks);
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(0, 0)), Is.False);
            Swing(axe, 0, 0);
            Swing(axe, 0, 0);
            Assert.That(At(0, 0), Is.EqualTo(Foundation));
        });
    }

    [Test]
    public async Task PlanksOverATableBelowBecomeFoundation()
    {
        await Floors();
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAtPosition("CFTableWooden", Maps.GridTileToLocal(_lowGrid.Owner, _lowGrid.Comp, new Vector2i(-2, 2)));
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Work.HoleAllowed(_highGrid.Owner, new Vector2i(-2, 2)), Is.False, "A table stands under it.");
        });
    }

    [Test]
    public async Task PlanksUnderAWallComeOffWhereNoHoleWouldOpen()
    {
        // With no room below the planks only come off to the foundation, so what is fixed to the tile is in no danger.
        await Floors(below: false);
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(1, 1, Planks);
            SEntMan.SpawnAtPosition("CFWallStone", Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(1, 1)));
            Assert.That(Swing(axe, 1, 1), Is.EqualTo(CFFloorSwing.Counted));
            Assert.That(Swing(axe, 1, 1), Is.EqualTo(CFFloorSwing.Broke));
            Assert.That(At(1, 1), Is.EqualTo(Foundation));
        });
    }

    [Test]
    public async Task ATileWithNothingUnderItIsLeftWhereNoHoleMayOpen()
    {
        // The test rule breaks stock's lattice, which is laid on space, the empty tile. With no room below it has
        // nothing to become but a hole, so it is left alone.
        await Floors(below: false);
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(0, 0, "Lattice");
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Nothing));
            Assert.That(At(0, 0), Is.EqualTo("Lattice"), "Never a hole into the void.");
        });
    }

    [Test]
    public async Task APickBreaksRoofTilesToPlanks()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            var pick = Tool("CFPick");
            Set(0, 0, Roof);
            for (var i = 0; i < 5; i++)
            {
                Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Nothing), "A hatchet does nothing to roof tiles.");
            }

            Assert.That(At(0, 0), Is.EqualTo(Roof));
            Swing(pick, 0, 0);
            Swing(pick, 0, 0);
            Assert.That(At(0, 0), Is.EqualTo(Roof));
            Assert.That(Swing(pick, 0, 0), Is.EqualTo(CFFloorSwing.Broke));
            Assert.That(At(0, 0), Is.EqualTo(Planks), "Three swings of a pick leave the planks under them.");
        });
    }

    [Test]
    public async Task AStairsTileIsNeverBroken()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            SEntMan.SpawnAtPosition("CFZLevelStairsWooden", Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(0, 0)));
            for (var i = 0; i < 10; i++)
            {
                Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Nothing));
            }

            Assert.That(At(0, 0), Is.EqualTo(Wood), "The floor under a stair stays.");
        });
    }

    [Test]
    public async Task PlanksUnderAWallAreNotOpened()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Set(0, 0, Planks);
            var wall = SEntMan.SpawnAtPosition("CFWallStone", Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(0, 0)));
            Assert.That(SEntMan.GetComponent<TransformComponent>(wall).Anchored);
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Nothing), "Nothing fixed to the floor is dropped into a hole.");
            Assert.That(At(0, 0), Is.EqualTo(Planks));

            SEntMan.DeleteEntity(wall);
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Counted), "With the wall gone it can be chopped.");
        });
    }

    [Test]
    public async Task ATileThatChangesStartsOver()
    {
        await Floors();
        await Server.WaitAssertion(() =>
        {
            var axe = Tool("CFHatchet");
            Swing(axe, 0, 0);
            Swing(axe, 0, 0);
            Set(0, 0, Planks);
            Set(0, 0, Wood);
            Assert.That(Swing(axe, 0, 0), Is.EqualTo(CFFloorSwing.Counted), "The two swings at the old floor are forgotten.");
            Assert.That(At(0, 0), Is.EqualTo(Wood));
        });
    }

    /// <summary>
    /// Through the interaction itself: a hatchet in hand, used on a wooden floor out of combat mode, swings by itself,
    /// a second each, until the planks show, and stops there. Used again, it goes through them.
    /// </summary>
    [Test]
    public async Task AHatchetUsedOnTheFloorChopsItAStageAtATime()
    {
        await Floors();
        var timing = Server.ResolveDependency<IGameTiming>();
        EntityUid hero = default;
        EntityUid axe = default;
        EntityCoordinates click = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAtPosition("CFFloorWorkTestHero", Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(0, 0)));
            axe = Tool("CFHatchet");
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, axe), "The hero takes the hatchet.");
            click = Maps.GridTileToLocal(_highGrid.Owner, _highGrid.Comp, new Vector2i(1, 0));
            SEntMan.System<SharedInteractionSystem>().InteractDoAfter(hero, axe, null, click, true);
        });

        await Pair.RunTicksSync((int) (timing.TickRate * 1.5f));
        await Server.WaitAssertion(() => Assert.That(At(1, 0), Is.EqualTo(Wood), "One swing is not enough."));

        await Pair.RunTicksSync((int) (timing.TickRate * 6f));
        await Server.WaitAssertion(() =>
        {
            Assert.That(At(1, 0), Is.EqualTo(Planks), "It went on swinging until the planks showed, and stopped.");
            SEntMan.System<SharedInteractionSystem>().InteractDoAfter(hero, axe, null, click, true);
        });

        await Pair.RunTicksSync((int) (timing.TickRate * 4f));
        await Server.WaitAssertion(() => Assert.That(At(1, 0), Is.Null, "Used again, it went through the planks."));
    }
}
