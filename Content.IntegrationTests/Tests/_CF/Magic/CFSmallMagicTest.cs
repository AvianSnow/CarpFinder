using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Items;
using Content.Server.CF.ZLevels.Core;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Actions.Components;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Surfaces;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Content.Shared.Timing;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>
/// Magic items with a small rule of their own (CFSmallMagicSystem, CFRaisedWaysSystem). The levels are small bare maps built
/// here, as in CFMovementGearTest.
/// </summary>
[TestFixture]
public sealed class CFSmallMagicTest : GameTest
{
    private const int Hp = 500;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSmallTestHero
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
        var hero = SEntMan.SpawnAtPosition("CFSmallTestHero", At(map, x, y));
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

    private EntityUid Put(string id, MapId map, int x, int y) => SEntMan.SpawnAtPosition(id, At(map, x, y));

    private void PutInHand(EntityUid hero, EntityUid item) =>
        Assert.That(Sys<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false));

    private int Total(EntityUid uid, CFBonusStat stat) => Sys<CFBonusSystem>().Total(uid, stat);

    [Test]
    public async Task AChokerSpeaksForItsWearer()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var hero = Put("CFSmallTestHero", map, 0, 0);
            var languages = SEntMan.EnsureComponent<CFLanguagesComponent>(hero);
            languages.Known.Clear();
            languages.Known.Add("Common");
            var choker = Put("CFChokerOfElocutionGreater", map, 0, 0);
            var speaks = Get<CFWornLanguagesComponent>(choker);
            Assert.That(speaks.Languages, Has.Count.EqualTo(3));
            Assert.That(Sys<InventorySystem>().TryEquip(hero, choker, "neck", silent: true, force: true));
            Assert.That(languages.Known, Has.Count.EqualTo(4));

            // Another language in place of the oldest, while it is worn.
            var oldest = speaks.Languages[0];
            var other = SProtoMan.EnumeratePrototypes<CFLanguagePrototype>()
                .First(l => l.Rarity == CFRarity.Common && l.ID != "Common" && !speaks.Languages.Contains(l.ID));
            Sys<CFSmallMagicSystem>().Engrave((choker, speaks), other.ID);
            Assert.That(languages.Known.Any(l => l == other.ID));
            Assert.That(languages.Known.Contains(oldest), Is.False);

            languages.Speaking = other.ID;
            Sys<InventorySystem>().TryUnequip(hero, "neck", silent: true, force: true);
            Assert.That(languages.Known, Has.Count.EqualTo(1));
            Assert.That(languages.Speaking, Is.Null);
        });
    }

    [Test]
    public async Task ABeltKeepsThingsThatWeighNothing()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, belt) = Hero(map, 0, 0, "CFRetrievalBelt", "belt");
            var hands = Sys<SharedHandsSystem>();
            var before = Sys<CFEncumbranceSystem>().CarriedTenths(hero);
            var dagger = Put("CFDagger", map, 0, 0);
            PutInHand(hero, dagger);
            hands.TrySelect(hero, dagger);
            Use(hero, "CFActRetrievalStore");
            Assert.That(hands.IsHolding(hero, dagger), Is.False);
            Assert.That(Sys<CFEncumbranceSystem>().CarriedTenths(hero), Is.EqualTo(before));

            // It is full, and a great weapon would not fit anyway.
            var sword = Put("CFGreatsword", map, 0, 0);
            PutInHand(hero, sword);
            hands.TrySelect(hero, sword);
            Assert.That(Sys<CFSmallMagicSystem>().TryStore((belt, Get<CFRetrievalBeltComponent>(belt)), hero), Is.False);
            hands.TryDrop(hero, sword, checkActionBlocker: false);

            Use(hero, "CFActRetrievalTake");
            Assert.That(hands.IsHolding(hero, dagger));
        });
    }

    [Test]
    public async Task AGreaterBeltTakesThreeButNothingHeavy()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, belt) = Hero(map, 0, 0, "CFRetrievalBeltGreater", "belt");
            var hands = Sys<SharedHandsSystem>();
            var small = Sys<CFSmallMagicSystem>();
            var comp = Get<CFRetrievalBeltComponent>(belt);
            for (var i = 0; i < 4; i++)
            {
                var dagger = Put(i == 0 ? "CFGreatsword" : "CFDagger", map, 0, 0);
                PutInHand(hero, dagger);
                hands.TrySelect(hero, dagger);
                Assert.That(small.TryStore((belt, comp), hero), Is.EqualTo(i > 0), $"item {i}");
                hands.TryDrop(hero, dagger, checkActionBlocker: false);
            }

            Assert.That(Sys<SharedContainerSystem>().GetContainer(belt, CFRetrievalBeltComponent.Container).ContainedEntities, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task ACollarInjectsItsElixirAsAFightBegins()
    {
        EntityUid elixir = default, hero = default;
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            EntityUid collar;
            (hero, collar) = Hero(map, 0, 0, "CFCollarOfTheShiftingSpider", "neck");
            elixir = Put("CFElixirOfLifeMinor", map, 0, 0);
            Assert.That(Sys<ItemSlotsSystem>().TryInsert(collar, CFElixirCollarComponent.Slot, elixir, null));
            var began = new CFFightStartedEvent(hero, true, true);
            SEntMan.EventBus.RaiseLocalEvent(hero, ref began);
            Assert.That(Get<CFBonusesComponent>(hero).Bonuses.Any(b => b.Stat == CFBonusStat.Saves && b.Trait == "Poison"));
            Assert.That(Health(hero), Is.EqualTo(Hp - 1));
        });
        await Seconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(elixir), Is.False));
    }

    [Test]
    public async Task ADelayingStoneIsSpentOnOneDeath()
    {
        EntityUid hero = default, stone = default;
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            (hero, stone) = Hero(map, 0, 0, "CFAeonStoneDelaying", "ears");
            var combat = Get<CFCombatantComponent>(hero);
            combat.Wounded = 4;
            Sys<CFEffectSystem>().DealDamage(hero, hero, Hp, "Slashing", critical: false);
            Assert.That(Sys<MobStateSystem>().IsDead(hero), Is.False);
            Assert.That(Sys<MobStateSystem>().IsCritical(hero));
            Assert.That(combat.Dying, Is.EqualTo(Sys<CFDyingSystem>().DeathValue(hero) - 1));
        });
        await Seconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(stone), Is.False);
            Assert.That(Sys<InventorySystem>().TryGetSlotEntity(hero, "ears", out var dull));
            Assert.That(Get<MetaDataComponent>(dull!.Value).EntityPrototype?.ID, Is.EqualTo("CFAeonStoneConsumed"));
            Assert.That(SEntMan.HasComponent<CFDeathDelayedComponent>(hero), Is.False);
            Sys<CFEffectSystem>().DealDamage(hero, hero, 50, "Slashing", critical: true);
            Assert.That(Sys<MobStateSystem>().IsDead(hero), "there is no second time");
        });
    }

    [Test]
    public async Task ACloakOfImmolationTakesFireAndAPreservingStoneSmothersIt()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, _) = Hero(map, 0, 0, "CFCloakOfImmolation", "neck");
            var bonuses = Sys<CFBonusSystem>();
            Sys<CFEffectSystem>().DealDamage(hero, hero, 5, "Cold", critical: false);
            Assert.That(bonuses.HasPersistent(hero, "Fire"), Is.False);
            Sys<CFEffectSystem>().DealDamage(hero, hero, 5, "Fire", critical: false);
            Assert.That(bonuses.HasPersistent(hero, "Fire"));
        });
    }

    [Test]
    public async Task APreservingStoneSmothersASmallWound()
    {
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var map = Level();
            (hero, _) = Hero(map, 0, 0, "CFAeonStonePreserving", "ears");
            Sys<CFBonusSystem>().AddPersistent(hero, "Acid", 0, 0, 3, null);
        });
        await Seconds(7);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Health(hero), Is.EqualTo(Hp));
            Assert.That(Sys<CFBonusSystem>().HasPersistent(hero, "Acid"), Is.False);
        });
    }

    [Test]
    public async Task LentSightEndsWithTheLastThingThatLendsIt()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, _) = Hero(map, 0, 0, "CFEyesOfTheCat", "eyes");
            var light = Sys<CFLightSystem>();
            var inventory = Sys<InventorySystem>();
            Assert.That(light.SeesInDimLight(hero));
            Assert.That(Total(hero, CFBonusStat.Perception), Is.EqualTo(2));
            Assert.That(inventory.TryEquip(hero, Put("CFMoonlitChain", map, 0, 0), "outerClothing", silent: true, force: true));
            inventory.TryUnequip(hero, "eyes", silent: true, force: true);
            Assert.That(light.SeesInDimLight(hero), "the chain still gives it");
            inventory.TryUnequip(hero, "outerClothing", silent: true, force: true);
            Assert.That(light.SeesInDimLight(hero), Is.False);

            Assert.That(inventory.TryEquip(hero, Put("CFTideplate", map, 0, 0), "outerClothing", silent: true, force: true));
            var walker = Get<CFTerrainWalkerComponent>(hero);
            Assert.That(walker.GearWaterBreathing);
            Assert.That(Sys<CFWaterSystem>().SwimBonus(hero, walker), Is.EqualTo(2));
            inventory.TryUnequip(hero, "outerClothing", silent: true, force: true);
            Assert.That(walker.GearWaterBreathing, Is.False);
            Assert.That(Sys<CFWaterSystem>().SwimBonus(hero, walker), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task AGloomBladeIsBetterInTheDark()
    {
        await Server.WaitAssertion(() =>
        {
            var config = Server.ResolveDependency<IConfigurationManager>();
            var before = config.GetCVar(CFCVars.LightRules);
            var map = Level();
            var blade = Put("CFGloomBlade", map, 0, 0);
            var weapons = Sys<CFWeaponSystem>();
            config.SetCVar(CFCVars.LightRules, false);
            Assert.That(weapons.TryStats(blade, out var day));
            Assert.That((day.Potency, day.Striking, day.DamageDice), Is.EqualTo((1, 0, 1)));
            config.SetCVar(CFCVars.LightRules, true);
            SEntMan.EnsureComponent<MapLightComponent>(Maps.GetMapOrInvalid(map)).AmbientLightColor = Color.Black;
            Assert.That(weapons.TryStats(blade, out var night));
            config.SetCVar(CFCVars.LightRules, before);
            Assert.That((night.Potency, night.Striking, night.DamageDice), Is.EqualTo((2, 1, 2)));
        });
    }

    [TestCase(0, 3, 1)]
    [TestCase(0, 2, 2)]
    public async Task ARopeGoesUpToALedge(int x, int y, int floors)
    {
        MapId low = default, high = default;
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            var maps = new MapId[floors + 1];
            for (var i = 0; i <= floors; i++)
            {
                maps[i] = Level();
                if (i > 0)
                    Open(maps[i], i == floors ? new Box2i(-3, -3, 3, 3) : new Box2i(-6, -6, 6, 6));
            }

            Combine(maps);
            (low, high) = (maps[0], maps[^1]);
            hero = Put("CFSmallTestHero", low, 0, y - 1);
            var ways = Sys<CFRaisedWaysSystem>();
            // A spot with no ledge beside it leads nowhere.
            Assert.That(ways.TryRaise(hero, At(low, 0, 0), "CFClimbingRope", 5), Is.Null);
            var laid = ways.TryRaise(hero, At(low, x, 3), "CFClimbingRope", 5);
            Assert.That(laid, Has.Count.EqualTo(floors));
            MoveTo(hero, At(low, x, 3));
            Hold(hero, MoveButtons.Up);
        });

        // It keeps walking, up the rope and onto the ledge by itself.
        var onLedge = false;
        for (var i = 0; i < 60 * floors && !onLedge; i++)
        {
            await Seconds(0.1f);
            await Server.WaitPost(() => onLedge = MapOf(hero) == high && Get<TransformComponent>(hero).GridUid != null);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(onLedge, "It steps off the rope onto the ledge.");
            Hold(hero, MoveButtons.None);
            Sys<SharedPhysicsSystem>().SetLinearVelocity(hero, Vector2.Zero);
        });
        await Seconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(MapOf(hero), Is.EqualTo(high));
            Assert.That(Health(hero), Is.EqualTo(Hp));
        });
    }

    [Test]
    public async Task ARopeGoesDownAHoleAndTheUnseenEdgeGoesWithIt()
    {
        EntityUid hero = default, rope = default, edge = default;
        List<EntityUid> laid = null!;
        MapId low = default;
        await Server.WaitAssertion(() =>
        {
            low = Level();
            var high = Level();
            Open(high, new Box2i(0, 0, 4, 4));
            Combine(low, high);
            hero = Put("CFSmallTestHero", high, 2, 5);
            laid = Sys<CFRaisedWaysSystem>().TryRaise(hero, At(high, 2, 4), "CFFreestandingLadder", 1);
            Assert.That(laid, Has.Count.EqualTo(1));
            Assert.That(MapOf(laid[0]), Is.EqualTo(low));
            edge = Get<CFFreeLadderComponent>(laid[0]).EdgeEntity!.Value;
            Assert.That(SEntMan.EntityExists(edge));
            Hold(hero, MoveButtons.Down);
        });
        await Seconds(5);
        await Server.WaitAssertion(() =>
        {
            Hold(hero, MoveButtons.None);
            Assert.That(MapOf(hero), Is.EqualTo(low));
            Assert.That(Health(hero), Is.EqualTo(Hp), "it climbed and did not fall");
            SEntMan.DeleteEntity(laid[0]);
        });
        await Seconds(0.3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(edge), Is.False));
    }

    [Test]
    public async Task AChestIsAKeyOnceAndKeepsWhatIsInIt()
    {
        EntityUid hero = default, dagger = default, chest = default;
        MapId map = default;
        await Server.WaitAssertion(() =>
        {
            map = Level();
            hero = Put("CFSmallTestHero", map, 0, 0);
            PutInHand(hero, Put("CFMarvelousMiniatureChest", map, 0, 0));
            Sys<SharedHandsSystem>().TryUseItemInHand(hero);
            chest = Find("CFMarvelousChest");
            var storage = Sys<EntityStorageSystem>();
            dagger = Put("CFDagger", map, 1, 1);
            storage.OpenStorage(chest);
            Sys<SharedTransformSystem>().SetCoordinates(dagger, Get<TransformComponent>(chest).Coordinates);
            storage.CloseStorage(chest, hero);
        });
        await Seconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(chest), Is.False);
            var key = Sys<SharedHandsSystem>().EnumerateHeld(hero).Single();
            Assert.That(Get<MetaDataComponent>(key).EntityPrototype?.ID, Is.EqualTo("CFMarvelousChestKey"));
            Assert.That(Sys<CFEncumbranceSystem>().ItemAndContentsTenths(key), Is.EqualTo(0));
            Assert.That(Get<TransformComponent>(dagger).ParentUid, Is.EqualTo(key));
            Get<CFActionPoolComponent>(hero).Stamina = 3;
            Sys<SharedHandsSystem>().TrySelect(hero, key);
            Sys<SharedHandsSystem>().TryUseItemInHand(hero);
            var unpacked = Find("CFMarvelousChestUnpacked");
            Assert.That(Get<TransformComponent>(dagger).ParentUid, Is.EqualTo(unpacked));
            Assert.That(SEntMan.HasComponent<CFKeyChestComponent>(unpacked), Is.False);
        });
    }

    private EntityUid Find(string id)
    {
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == id)
                return uid;
        }

        Assert.Fail($"there is no {id}");
        return default;
    }

    [Test]
    public async Task AKnockerMakesADoorAndGivesTheWallBack()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var hero = Put("CFSmallTestHero", map, 0, 0);
            var knocker = Put("CFInsistentDoorKnocker", map, 0, 0);
            PutInHand(hero, knocker);
            var ways = Sys<CFRaisedWaysSystem>();
            var wall = Put("CFWallStone", map, 1, 0);
            var behind = Put("CFWallStone", map, 2, 0);
            Assert.That(ways.TryKnock(hero, knocker, At(map, 1, 0), "CFKnockedDoor"), Is.Null, "too thick");
            Assert.That(ways.TryKnock(hero, knocker, At(map, 0, 1), "CFKnockedDoor"), Is.Null, "no wall");
            SEntMan.DeleteEntity(behind);
            var door = ways.TryKnock(hero, knocker, At(map, 1, 0), "CFKnockedDoor");
            Assert.That(door, Is.Not.Null);
            Assert.That(SEntMan.EntityExists(wall), Is.False);
            Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, knocker), Is.False);

            var comp = Get<CFKnockedDoorComponent>(door!.Value);
            var other = Put("CFSmallTestHero", map, 1, 0);
            Assert.That(ways.TryRelease((door.Value, comp), hero), Is.False, "someone is in the doorway");
            SEntMan.DeleteEntity(other);
            Assert.That(ways.TryRelease((door.Value, comp), hero));
            Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, knocker));
            Assert.That(SEntMan.EntityExists(door.Value), Is.False);
            Find("CFWallStone");
        });
    }

    [Test]
    public async Task AnEternalEruptionComesBack()
    {
        EntityUid hero = default, bead = default;
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            hero = Put("CFSmallTestHero", map, -5, -5);
            bead = Put("CFEternalEruption", map, 5, 5);
            Get<CFReformsComponent>(bead).Seconds = 3;
            var land = new LandEvent(hero, false);
            SEntMan.EventBus.RaiseLocalEvent(bead, ref land);
            Assert.That(Get<CFThrownBlastComponent>(bead).Spent);
        });
        await Seconds(1);
        await Server.WaitAssertion(() => Assert.That(Get<TransformComponent>(bead).ParentUid, Is.EqualTo(hero)));
        await Seconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, bead));
            Assert.That(Get<CFThrownBlastComponent>(bead).Spent, Is.False);
        });
    }

    [Test]
    public async Task EveryFaceOfAMadcapTopWorks()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var action = Put("CFActSpinTheTop", map, 0, 0);
            var table = Get<CFDegreeEffectsComponent>(action).Effects.OfType<CFRollTableEffect>().Single();
            Assert.That(table.Rolls.Sum(r => r.Weight), Is.EqualTo(20));
            for (var face = 0; face < 20; face++)
            {
                var hero = Put("CFSmallTestHero", map, 0, 0);
                var foe = Put("CFSmallTestHero", map, 2, 0);
                var args = Sys<CFEffectSystem>().BuildArgs(action, hero, foe, null, null, out _);
                table.Run(SEntMan, args, face);
                Assert.That(args.User, Is.EqualTo(hero));
                SEntMan.DeleteEntity(hero);
                SEntMan.DeleteEntity(foe);
            }
        });
    }

    [Test]
    public async Task ABondHelpsBoth()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var hero = Put("CFSmallTestHero", map, 0, 0);
            var friend = Put("CFSmallTestHero", map, 1, 0);
            var action = Put("CFActLoversBond", map, 0, 0);
            Sys<CFEffectSystem>().ResolveTarget(action, hero, friend);
            foreach (var one in new[] { hero, friend })
            {
                Assert.That(Total(one, CFBonusStat.Saves), Is.EqualTo(1));
                Assert.That(Get<CFCombatantComponent>(one).TemporaryHp, Is.EqualTo(10));
            }
        });
    }

    [Test]
    public async Task HandwrapsArmTheFists()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, _) = Hero(map, 0, 0, "CFHandwrapsOfMightyBlows2Striking", "gloves");
            Assert.That((Total(hero, CFBonusStat.UnarmedPotency), Total(hero, CFBonusStat.UnarmedDice)), Is.EqualTo((2, 1)));
            Sys<InventorySystem>().TryUnequip(hero, "gloves", silent: true, force: true);
            Assert.That((Total(hero, CFBonusStat.UnarmedPotency), Total(hero, CFBonusStat.UnarmedDice)), Is.EqualTo((0, 0)));
        });
    }

    [Test]
    public async Task AShadowSignetAimsPastTheArmor()
    {
        await Server.WaitAssertion(() =>
        {
            var map = Level();
            var (hero, _) = Hero(map, 0, 0, "CFShadowSignet", "gloves");
            // Nobody gets through this armor, and anyone gets past these reflexes.
            var foe = Put("CFSmallTestHero", map, 2, 0);
            var combat = Get<CFCombatantComponent>(foe);
            combat.ArmorClass = 200;
            var spell = Put("CFIgnition", map, 0, 0);
            var effects = Sys<CFEffectSystem>();
            for (var i = 0; i < 10; i++)
            {
                effects.ResolveTarget(spell, hero, foe);
            }

            Assert.That(combat.CurrentHp, Is.EqualTo(Hp));
            Get<CFShadowSignetWearerComponent>(hero).Against = CFDefenseType.Reflex;
            for (var i = 0; i < 10; i++)
            {
                effects.ResolveTarget(spell, hero, foe);
            }

            Assert.That(combat.CurrentHp, Is.LessThan(Hp));
        });
    }
}
