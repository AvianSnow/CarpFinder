#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Surfaces;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>
/// Worn items that move their wearer: borrowed wings, a caught fall, climbing walls and a short teleport. The levels are
/// small bare maps built here, as in CFZLevelTest.
/// </summary>
[TestFixture]
public sealed class CFMovementGearTest : GameTest
{
    private const int Hp = 500;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFMoveTestHero
  components:
  - type: CFCombatant
    level: 5
    armorClass: 10
    maxHp: 500
    currentHp: 500
    printedReflex: -60
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
";

    private readonly List<(MapId Map, Entity<MapGridComponent> Grid)> _levels = new();

    private T Sys<T>() where T : IEntitySystem => SEntMan.System<T>();
    private T Get<T>(EntityUid uid) where T : IComponent => SEntMan.GetComponent<T>(uid);
    private SharedMapSystem Maps => Sys<SharedMapSystem>();
    private MapId MapOf(EntityUid uid) => Get<TransformComponent>(uid).MapID;
    private int Health(EntityUid uid) => Get<CFCombatantComponent>(uid).CurrentHp;
    private bool Flies(EntityUid uid) => Sys<CFCreatureFlightSystem>().CanFly(uid);

    private Task Seconds(float seconds) =>
        Pair.RunTicksSync((int) (Server.ResolveDependency<IGameTiming>().TickRate * seconds));

    private MapId Level(int half = 6)
    {
        var map = Maps.CreateMap(out var id);

        // Air, or the vacuum of a bare map hurts whoever is watched for more than a few seconds.
        var air = new GasMixture(2500f) { Temperature = Atmospherics.T20C };
        air.SetMoles(Gas.Oxygen, 21.8f);
        air.SetMoles(Gas.Nitrogen, 82.1f);
        Sys<AtmosphereSystem>().SetMapAtmosphere(map, false, air);
        var grid = Maps.CreateGridEntity(id);
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -half; x <= half; x++)
        {
            for (var y = -half; y <= half; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        _levels.Add((id, grid));
        return id;
    }

    private void Combine(params MapId[] maps)
    {
        var levels = Sys<CFZLevelsSystem>();
        var depths = new Dictionary<EntityUid, int>();
        for (var i = 0; i < maps.Length; i++)
        {
            depths[Maps.GetMapOrInvalid(maps[i])] = i;
        }

        Assert.That(levels.TryAddMapsIntoNetwork(levels.CreateMapNetwork(), depths));
    }

    private void Open(MapId map, Box2i tiles)
    {
        var grid = _levels.Find(l => l.Map == map).Grid;
        for (var x = tiles.Left; x <= tiles.Right; x++)
        {
            for (var y = tiles.Bottom; y <= tiles.Top; y++)
            {
                Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), Tile.Empty);
            }
        }
    }

    private EntityCoordinates At(MapId map, int x, int y)
    {
        var grid = _levels.Find(l => l.Map == map).Grid;
        return Maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, y));
    }

    private Vector2i TileOf(EntityUid uid) => Vector2Helpers.Floored(Sys<SharedTransformSystem>().GetWorldPosition(uid));

    private void MoveTo(EntityUid uid, EntityCoordinates at)
    {
        Sys<SharedTransformSystem>().SetCoordinates(uid, at);
        Sys<SharedPhysicsSystem>().WakeBody(uid);
    }

    private (EntityUid Hero, EntityUid Item) Hero(MapId map, int x, int y, string item, string slot)
    {
        var hero = SEntMan.SpawnAtPosition("CFMoveTestHero", At(map, x, y));
        var worn = SEntMan.SpawnAtPosition(item, At(map, x, y));
        Assert.That(Sys<InventorySystem>().TryEquip(hero, worn, slot, silent: true, force: true));
        return (hero, worn);
    }

    private Entity<ActionComponent> Action(EntityUid hero, string id)
    {
        return Sys<SharedActionsSystem>().GetActions(hero).Single(a => Get<MetaDataComponent>(a).EntityPrototype?.ID == id);
    }

    private void Use(EntityUid hero, string id, byte mode = 0)
    {
        var action = Action(hero, id);
        if (mode > 0)
            Get<CFModeChoiceComponent>(action).Chosen = mode;
        Sys<SharedActionsSystem>().PerformAction(hero, action);
    }

    private void Hold(EntityUid hero, MoveButtons buttons)
    {
        Get<InputMoverComponent>(hero).HeldMoveButtons = buttons;
        Sys<SharedPhysicsSystem>().WakeBody(hero);
    }

    /// <summary>Two levels with a hole over (0, 0) to (4, 4), and a hero of the upper one beside it.</summary>
    private (MapId Low, MapId High) Pit()
    {
        var low = Level();
        var high = Level();
        Open(high, new Box2i(0, 0, 4, 4));
        Combine(low, high);
        return (low, high);
    }

    [Test]
    public async Task WingedSandalsCarryTheirWearerOverAHoleAndBack()
    {
        MapId high = default;
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            (_, high) = Pit();
            (hero, _) = Hero(high, -2, 2, "CFWingedSandals", "shoes");
            Assert.That(Flies(hero), Is.False);
            Use(hero, "CFActWingedSandals");
            Assert.That(Flies(hero));
            Assert.That(Sys<CFCreatureFlightSystem>().FlyFeet(hero), Is.EqualTo(30));
            Assert.That(Get<CFBorrowedFlightComponent>(hero).Wings, Has.Count.EqualTo(1));
            MoveTo(hero, At(high, 2, 2));
        });
        await Seconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high), "It hovers.");
            Assert.That(TileOf(hero), Is.EqualTo(new Vector2i(2, 2)));

            // Time is nearly up: it is told, and the end carries it to floor.
            Get<CFBorrowedFlightComponent>(hero).Until = SGameTiming.CurTime + TimeSpan.FromSeconds(1);
        });
        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Get<CFBorrowedFlightComponent>(hero).Warned));
        await Seconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Flies(hero), Is.False);
            Assert.That(MapOf(hero), Is.EqualTo(high), "It glides to the edge and does not fall.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
            var at = TileOf(hero);
            Assert.That(at.X is < 0 or > 4 || at.Y is < 0 or > 4, $"On floor, not at {at}.");
        });
    }

    [Test]
    public async Task TakingTheSandalsOffEndsTheFlight()
    {
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            var (_, high) = Pit();
            (hero, _) = Hero(high, -2, 2, "CFWingedSandals", "shoes");
            Use(hero, "CFActWingedSandals");
            Assert.That(Flies(hero));
            Assert.That(Sys<InventorySystem>().TryUnequip(hero, "shoes", silent: true, force: true));
        });
        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Flies(hero), Is.False));
    }

    [Test]
    public async Task WingedSandalsCatchOneFall()
    {
        MapId low = default, high = default;
        EntityUid hero = default, bare = default;
        await Server.WaitAssertion(() =>
        {
            (low, high) = Pit();
            (hero, _) = Hero(high, 1, 1, "CFWingedSandals", "shoes");
            bare = SEntMan.SpawnAtPosition("CFMoveTestHero", At(high, 3, 3));
        });
        await Seconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(MapOf(bare), Is.EqualTo(low));
            Assert.That(Health(hero), Is.EqualTo(Hp), "Set down gently.");
            Assert.That(Health(bare), Is.LessThan(Hp));
            MoveTo(hero, At(high, 1, 1));
        });
        await Seconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(Health(hero), Is.LessThan(Hp), "Not again within 10 minutes.");
        });
    }

    [Test]
    public async Task TheCloakGivesWingsOrABatsShape()
    {
        EntityUid winged = default, bat = default;
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            (winged, _) = Hero(map, 0, 0, "CFCloakOfTheBat", "neck");
            (bat, _) = Hero(map, 2, 0, "CFCloakOfTheBat", "neck");
            Assert.That(Sys<CFBonusSystem>().Total(winged, CFBonusStat.SkillChecks, skill: "Stealth"), Is.EqualTo(2));

            Use(winged, "CFActCloakOfTheBat", 1);
            Assert.That(Sys<CFCreatureFlightSystem>().FlyFeet(winged), Is.EqualTo(30));
            Assert.That(SEntMan.HasComponent<CFBattleFormComponent>(winged), Is.False);

            Use(bat, "CFActCloakOfTheBat", 2);
            Assert.That(Sys<CFCreatureFlightSystem>().FlyFeet(bat), Is.EqualTo(20));
            Assert.That(SEntMan.HasComponent<CFBattleFormComponent>(bat));
        });
        await Seconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Flies(bat), "The cloak is still worn under the shape.");
            Sys<CFBattleFormSystem>().End(bat);
        });
        await Seconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Flies(bat), Is.False, "The wings go with the shape.");
            Assert.That(Flies(winged));
        });
    }

    /// <summary>Two levels, with a wall at (2, 1) below and open air over the tiles west of it.</summary>
    private (MapId Low, MapId High) Cliff(string wall = "CFWallStone", bool open = true)
    {
        var low = Level();
        var high = Level();
        SEntMan.SpawnAtPosition(wall, At(low, 2, 1));
        if (open)
            Open(high, new Box2i(-2, -2, 1, 3));
        Combine(low, high);
        return (low, high);
    }

    [TestCase("CFSlippersOfSpiderClimbing", "CFActSpiderClimb")]
    [TestCase("CFBootsOfFreeRunning", "CFActFreeRunning")]
    public async Task AWallIsClimbedAndRunDownAgain(string item, string action)
    {
        MapId low = default, high = default;
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            (low, high) = Cliff();
            (hero, _) = Hero(low, 1, 1, item, "shoes");
            MoveTo(hero, At(low, 1, 1).Offset(new Vector2(0.1f, 0)));
            Hold(hero, MoveButtons.Right);
        });
        await Seconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "Not before the action.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
            Assert.That(SEntMan.Count<CFWallGripComponent>(), Is.Zero);
            MoveTo(hero, At(low, 1, 1).Offset(new Vector2(0.1f, 0)));
            Use(hero, action);
        });

        // It keeps walking, up the wall and onto its top by itself.
        var onTop = false;
        for (var i = 0; i < 40 && !onTop; i++)
        {
            await Seconds(0.1f);
            await Server.WaitPost(() => onTop = MapOf(hero) == high && SEntMan.GetComponent<TransformComponent>(hero).GridUid != null);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(onTop, "It steps off onto the wall's top.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
            Hold(hero, MoveButtons.None);
            Sys<SharedPhysicsSystem>().SetLinearVelocity(hero, Vector2.Zero);
            MoveTo(hero, At(high, 2, 1));
        });
        await Seconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high), "It stands on the wall's top.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
            MoveTo(hero, At(high, 5, 1));
        });
        await Seconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Count<CFWallGripComponent>(), Is.Zero, "The grips go once it has left.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
            MoveTo(hero, At(high, 1, 1));
        });
        await Seconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low), "Off the top is down the wall.");
            Assert.That(Health(hero), Is.EqualTo(Hp));
        });
    }

    [TestCase("CFWallStone", false)]
    [TestCase("CFWallDirtIndestructible", true)]
    public async Task SomeWallsCannotBeClimbed(string wall, bool open)
    {
        MapId low = default;
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            (low, _) = Cliff(wall, open);
            (hero, _) = Hero(low, 1, 1, "CFSlippersOfSpiderClimbing", "shoes");
            MoveTo(hero, At(low, 1, 1).Offset(new Vector2(0.1f, 0)));
            Use(hero, "CFActSpiderClimb");
            Hold(hero, MoveButtons.Right);
        });
        await Seconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(SEntMan.Count<CFWallGripComponent>(), Is.Zero);
        });
    }

    [Test]
    public async Task AGripHoldsNobodyElse()
    {
        MapId low = default;
        EntityUid other = default;
        await Server.WaitAssertion(() =>
        {
            (low, _) = Cliff();
            var (hero, _) = Hero(low, 1, 1, "CFSlippersOfSpiderClimbing", "shoes");
            MoveTo(hero, At(low, 1, 1).Offset(new Vector2(0.1f, 0)));
            Use(hero, "CFActSpiderClimb");
            Hold(hero, MoveButtons.Right);
            other = SEntMan.SpawnAtPosition("CFMoveTestHero", At(low, 1, 1));
            Hold(other, MoveButtons.Right);
        });
        await Seconds(0.3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Count<CFWallGripComponent>(), Is.EqualTo(1)));
        await Seconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(other), Is.EqualTo(low));
            Assert.That(SEntMan.HasComponent<CFLadderClimberComponent>(other), Is.False);
        });
    }

    [Test]
    public async Task FreeRunningBootsHelpWithBalanceAndJumps()
    {
        await Server.WaitAssertion(() =>
        {
            var (hero, _) = Hero(Level(), 0, 0, "CFBootsOfFreeRunning", "shoes");
            var bonuses = Sys<CFBonusSystem>();
            Assert.That(bonuses.Total(hero, CFBonusStat.Balance), Is.EqualTo(1));
            Assert.That(bonuses.Total(hero, CFBonusStat.Jump), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task TheCapeVanishesInSmoke()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            Open(map, new Box2i(-3, 4, -2, 5));
            for (var y = -6; y <= 6; y++)
            {
                SEntMan.SpawnAtPosition("CFWallStone", At(map, 4, y));
            }

            var (hero, _) = Hero(map, 0, 0, "CFCharlatansCape", "neck");
            SEntMan.SpawnAtPosition("CFMoveTestHero", At(map, 0, 3));
            var action = Action(hero, "CFActCharlatansCape");
            var actions = Sys<SharedActionsSystem>();
            var pool = Get<CFActionPoolComponent>(hero);
            var before = pool.Stamina;

            void Go(int x, int y) => actions.PerformAction(hero, action, new CFTranslocateEvent { Target = At(map, x, y) });

            Go(4, 0);
            Assert.That(TileOf(hero), Is.EqualTo(Vector2i.Zero), "Not into a wall.");
            Go(5, 0);
            Assert.That(TileOf(hero), Is.EqualTo(Vector2i.Zero), "Not past one.");
            Go(0, 3);
            Assert.That(TileOf(hero), Is.EqualTo(Vector2i.Zero), "Not onto someone.");
            Go(-2, 4);
            Assert.That(TileOf(hero), Is.EqualTo(Vector2i.Zero), "Not into thin air.");
            Assert.That(pool.Stamina, Is.EqualTo(before), "None of that cost anything.");
            Assert.That(SEntMan.Count<CFGasTileComponent>(), Is.Zero);

            Go(-4, -3);
            Assert.That(TileOf(hero), Is.EqualTo(new Vector2i(-4, -3)));
            Assert.That(pool.Stamina, Is.EqualTo(before - 2).Within(0.01));
            Assert.That(SEntMan.Count<CFGasTileComponent>(), Is.EqualTo(2), "Smoke at both ends.");
        });
    }
}
