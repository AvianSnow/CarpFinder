using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Atmos.Components;
using Content.Server.CF.Adventure;
using Content.Shared.Atmos;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Shop;
using Content.Shared.Parallax;
using Content.Shared.Stacks;
using Content.Server.Procedural;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Shared.Decals;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Content.Shared.Wall;
using Robust.Shared.EntitySerialization.Systems;
using Content.Shared.EntityTable;
using Content.Shared.Procedural;
using Content.Shared.Teleportation.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameStates;
using Robust.Shared.Utility;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>GM Core's budgets, and real generated sites.</summary>
[TestFixture]
[TestOf(typeof(CFAdventureSiteSystem))]
public sealed class CFAdventureSiteTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    // A stock room from the salvage set, tagged so a test dungeon must use it.
    [TestPrototypes]
    private const string Prototypes = @"
- type: Tag
  id: CFTestPrefabRoom

- type: dungeonRoom
  id: CFTestPrefabScience
  size: 5,5
  atlas: /Maps/Dungeon/experiment.yml
  offset: 0,18
  tags:
  - CFTestPrefabRoom

- type: adventureSite
  id: CFTestPrefabDungeon
  generator: !type:CFRoomsGenerator
    size: 21
    rooms: [ Storeroom ]
    prefabTag: CFTestPrefabRoom
    prefabChance: 1
  wall: CFWallStonebrick
  encounters: [ Low ]
  creatures: [ Vermin ]

# An undead only tests use: its id has Test in it, so no pool takes it by its trait.
- type: entity
  parent: CFMobZombieShambler
  id: CFTestPoolUndead

# A village whose houses are all hand-mapped ones, when one is mapped.
- type: adventureSite
  id: CFTestPrefabVillage
  generator: !type:CFHousesGenerator
    size: 40
    maxBuildings: 6
    buildings:
    - name: House
      min: 2
      minWidth: 7
      maxWidth: 9
      minDepth: 9
      maxDepth: 10
      rooms: [ LivingRoom ]
      prefabTag: CFVillageHouse
      prefabChance: 1
    materials:
    - name: Wood
      wall: CFWallWooden
      doors: [ CFWoodenDoor ]
      floors: [ CFFloorOakWoodPlanks ]
  wall: CFWallWooden
  encounters: [ Low ]
  creatures: [ Vermin ]

- type: creaturePool
  id: CFTestPoolMixed
  includes: [ Vermin ]
  creatures: [ CFMobWolf ]
  exclude: [ CFMobGiantRat ]
";

    private CFAdventureSiteSystem Sites => SEntMan.System<CFAdventureSiteSystem>();

    private CFAdventureSitePrototype Cave => Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Cave"));

    private int XpOf(EntProtoId id, int partyLevel, bool weak = false)
    {
        var factory = SEntMan.ComponentFactory;
        Assert.That(Server.ProtoMan.Index(id).TryComp(out CFCombatantComponent combat, factory));
        CFExperienceAwards.TryAdversary(combat!.Level - (weak ? 1 : 0) - partyLevel, out var xp);
        return xp;
    }

    private int LevelOf(EntProtoId id)
    {
        Assert.That(Server.ProtoMan.Index(id).TryComp(out CFCombatantComponent combat, SEntMan.ComponentFactory));
        return combat!.Level;
    }

    private async Task<EntityCoordinates> Build(int level, int size, int seed, CFAdventureSitePrototype site = null)
    {
        Task<EntityCoordinates?> job = default!;
        await Server.WaitPost(() => job = Sites.Generate(site ?? Cave, level, size, seed));

        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(job.IsCompleted, "The site should finish generating.");
        var entrance = await job;
        Assert.That(entrance, Is.Not.Null);
        return entrance!.Value;
    }

    [Test]
    public void BudgetsFollowTheTable()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterRules.Budget(CFThreat.Low, 4), Is.EqualTo(60));
            Assert.That(CFEncounterRules.Budget(CFThreat.Moderate, 4), Is.EqualTo(80));
            Assert.That(CFEncounterRules.Budget(CFThreat.Severe, 4), Is.EqualTo(120));
            Assert.That(CFEncounterRules.Budget(CFThreat.Extreme, 4), Is.EqualTo(160));
            Assert.That(CFEncounterRules.Budget(CFThreat.Moderate, 5), Is.EqualTo(100), "One more character adds 20.");
            Assert.That(CFEncounterRules.Budget(CFThreat.Severe, 3), Is.EqualTo(90), "One fewer takes 30.");
            Assert.That(CFEncounterRules.Budget(CFThreat.Moderate, 1), Is.EqualTo(20));
            Assert.That(CFEncounterRules.Budget(CFThreat.Trivial, 4), Is.EqualTo(40));
            Assert.That(CFEncounterRules.Budget(CFThreat.Trivial, 6), Is.EqualTo(60), "Trivial adds 10 a character.");
            Assert.That(CFEncounterRules.Budget(CFThreat.Low, 5), Is.EqualTo(75), "Low adds 15 a character, not 20.");
            Assert.That(CFEncounterRules.Budget(CFThreat.Low, 2), Is.EqualTo(30));
            Assert.That(CFEncounterRules.Budget(CFThreat.Extreme, 5), Is.EqualTo(200));
            Assert.That(CFEncounterRules.Budget(CFThreat.Extreme, 1), Is.EqualTo(40));
        });
    }

    /// <summary>GM Core's creature costs, and what may not be picked at all.</summary>
    [Test]
    public void CreatureCostsFollowTheTable()
    {
        var expected = new Dictionary<int, int>
        {
            { -4, 10 }, { -3, 15 }, { -2, 20 }, { -1, 30 }, { 0, 40 }, { 1, 60 }, { 2, 80 }, { 3, 120 }, { 4, 160 },
        };

        Assert.Multiple(() =>
        {
            foreach (var (relative, xp) in expected)
            {
                Assert.That(CFEncounterRules.TryCost(5 + relative, 5, false, out var cost), $"Party level {relative:+0;-0;+0} may be picked.");
                Assert.That(cost, Is.EqualTo(xp));
            }

            Assert.That(CFEncounterRules.TryCost(10, 5, false, out _), Is.False, "Party level + 5 is never picked.");
            Assert.That(CFEncounterRules.TryCost(0, 5, false, out _), Is.False, "Party level - 5 is never picked.");
            Assert.That(CFEncounterRules.TryCost(10, 5, true, out var weak) && weak == 160, "A weak + 5 counts as + 4.");
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Moderate), Is.EqualTo(2));
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Severe), Is.EqualTo(4));
        });
    }

    /// <summary>
    /// The bug players met: a level 1 party of four, two ghouls (level 1) and four skeleton guards (level -1) in one room,
    /// 160 XP, an extreme fight. As a moderate quest fight, weak saves only 40 of it, so it is reported as over (and a
    /// quarry that must all appear is then set out apart); a group that may come smaller is trimmed to fit.
    /// </summary>
    [Test]
    public void AQuestFightIsWeakenedToItsBudget()
    {
        var levels = new List<int> { 1, 1, -1, -1, -1, -1 };
        var (weak, cost) = CFEncounterRules.WeakenToFit(levels, 1, CFEncounterRules.Budget(CFThreat.Moderate, 4));

        Assert.Multiple(() =>
        {
            Assert.That(weak.All(w => w), "Everything is made weak before giving up.");
            Assert.That(cost, Is.EqualTo(100), "Two weak ghouls (level -1 by Monster Core, 20 each) and four weak guards (15 each).");
        });

        var (fewWeak, fewCost) = CFEncounterRules.WeakenToFit(new List<int> { 1, 1, 1 }, 1, 100);
        Assert.Multiple(() =>
        {
            Assert.That(fewCost, Is.LessThanOrEqualTo(100), "Three ghouls (120) fit 100 with one made weak (40 + 40 + 20).");
            Assert.That(fewWeak.Count(w => w), Is.EqualTo(1), "Only as many are made weak as it takes.");
        });

        var (keep, _, trimmed) = CFEncounterRules.TrimToFit(levels, 1, CFEncounterRules.Budget(CFThreat.Low, 2));
        Assert.Multiple(() =>
        {
            Assert.That(trimmed, Is.LessThanOrEqualTo(30), "A low fight for two is 30 XP.");
            Assert.That(keep.Count(k => k), Is.LessThan(levels.Count), "What still does not fit is left out.");
        });
    }

    private static readonly CFThreat[] FiveRooms =
        { CFThreat.Low, CFThreat.Low, CFThreat.Moderate, CFThreat.Moderate, CFThreat.Severe };

    /// <summary>A standard voyage of three floors climbs to a severe core and never past it, for every party size.</summary>
    [Test]
    public void AStandardDescentClimbsToASevereCore()
    {
        Assert.Multiple(() =>
        {
            foreach (var size in new[] { 1, 2, 3, 4, 5, 6 })
            {
                var ceiling = CFEncounterPacing.Ceiling(CFDungeonKind.Standard, size);
                Assert.That(ceiling, Is.EqualTo(Math.Max(30, 120 * size / 4)), $"Severe for {size}.");

                var previous = 0;
                for (var floor = 0; floor < 3; floor++)
                {
                    var slots = CFEncounterPacing.Slots(FiveRooms, size, new CFDungeonPacing(CFDungeonKind.Standard, floor, 3));
                    Assert.That(slots, Has.Count.EqualTo(FiveRooms.Length), "The number of rooms is the site's.");
                    foreach (var slot in slots)
                    {
                        Assert.That(slot.Budget, Is.LessThanOrEqualTo(ceiling), $"Floor {floor} for {size} stays under severe.");
                        if (slot.Quiet)
                            continue;

                        Assert.That(slot.Budget, Is.GreaterThanOrEqualTo(previous), "Fights only get harder toward the core.");
                        previous = slot.Budget;
                    }

                    Assert.That(slots[^1].Core, Is.EqualTo(floor == 2), "Only the deepest floor's last room is the core.");
                }

                Assert.That(previous, Is.EqualTo(ceiling), "The core is the ceiling.");
            }

            var first = CFEncounterPacing.Slots(FiveRooms, 4, new CFDungeonPacing(CFDungeonKind.Standard, 0, 3));
            Assert.That(first.All(s => s.Budget is >= 40 and <= 60), "The first floor is trivial to low.");
        });
    }

    /// <summary>A mega dungeon's deep floors are severe and only its core extreme.</summary>
    [Test]
    public void AMegaDescentEndsInAnExtremeCore()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterPacing.Ceiling(CFDungeonKind.Mega, 4), Is.EqualTo(160));
            Assert.That(CFEncounterPacing.Ceiling(CFDungeonKind.Mega, 6), Is.EqualTo(240));

            var deep = CFEncounterPacing.Slots(new[] { CFThreat.Moderate, CFThreat.Severe }, 4,
                new CFDungeonPacing(CFDungeonKind.Mega, 3, 5));
            Assert.That(deep.All(s => s.Budget <= 120), "Above the core, a mega dungeon is at most severe.");
            Assert.That(deep[^1].Budget, Is.EqualTo(120));

            var core = CFEncounterPacing.Slots(FiveRooms, 4, new CFDungeonPacing(CFDungeonKind.Mega, 4, 5));
            Assert.That(core[^1].Budget, Is.EqualTo(160));
            Assert.That(core.Take(core.Count - 1).All(s => s.Budget <= 120), "Only the core is extreme.");

            var village = CFEncounterPacing.Slots(new[] { CFThreat.Low, CFThreat.Moderate }, 4, new CFDungeonPacing(CFDungeonKind.Mega, 0, 5));
            Assert.That(village.All(s => s.Budget <= 60), "The first stage is trivial to low.");
        });
    }

    [Test]
    public void AQuarterOfAFloorsRoomsAreQuiet()
    {
        Assert.Multiple(() =>
        {
            var slots = CFEncounterPacing.Slots(FiveRooms, 4, new CFDungeonPacing(CFDungeonKind.Standard, 0, 3));
            Assert.That(slots.Count(s => s.Quiet), Is.EqualTo(1), "One of the four rooms before the last.");
            Assert.That(slots[^1].Quiet, Is.False, "The floor's last fight always happens.");
            Assert.That(CFEncounterPacing.Slots(new[] { CFThreat.Low, CFThreat.Moderate }, 4,
                new CFDungeonPacing(CFDungeonKind.Standard, 0, 1)).Any(s => s.Quiet), Is.False, "Two rooms are both fights.");
            Assert.That(CFEncounterPacing.Slots(FiveRooms, 4, null).Any(s => s.Quiet), Is.False, "An unpaced site keeps all its fights.");
        });
    }

    /// <summary>At party level 1 or 2 nothing above + 2 is picked, boss fights included.</summary>
    [Test]
    public void LowLevelPartiesMeetNothingAbovePlusTwo()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Extreme, 1), Is.EqualTo(2));
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Severe, 2), Is.EqualTo(2));
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Extreme, 3), Is.EqualTo(4));
            Assert.That(CFEncounterRules.MaxRelative(CFThreat.Low, 5), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ALevelOneCoreHasNothingAbovePlusTwo()
    {
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 25; i++)
            {
                var plan = Sites.PlanEncounter(Sites.CreaturesFor(Cave), CFThreat.Severe, 120, 1, 4);
                Assert.That(plan.All(c => LevelOf(c.Id) - (c.Weak ? 1 : 0) - 1 <= 2), "No + 3 or + 4 boss at level 1.");
                Assert.That(plan.Sum(c => XpOf(c.Id, 1, c.Weak)), Is.LessThanOrEqualTo(120));
            }
        });
    }

    [Test]
    public void TheHardestThreatIsFoundAndOrdinaryRoomsAreCapped()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterRules.Hardest(new[] { CFThreat.Low, CFThreat.Severe, CFThreat.Moderate }), Is.EqualTo(1));
            Assert.That(CFEncounterRules.Hardest(new[] { CFThreat.Moderate, CFThreat.Moderate }), Is.EqualTo(1));
            Assert.That(CFEncounterRules.Hardest(new[] { CFThreat.Trivial, CFThreat.Low }), Is.EqualTo(1));
            Assert.That(CFEncounterRules.StandardRoom(CFThreat.Extreme), Is.EqualTo(CFThreat.Moderate));
            Assert.That(CFEncounterRules.StandardRoom(CFThreat.Low), Is.EqualTo(CFThreat.Low));
            Assert.That(CFEncounterRules.QuestThreat(CFQuestTier.Major), Is.EqualTo(CFThreat.Severe));
        });
    }

    [Test]
    public void TreasureFollowsTheTable()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterRules.TreasureCopper(1, CFThreat.Low), Is.EqualTo(1300));
            Assert.That(CFEncounterRules.TreasureCopper(1, CFThreat.Moderate), Is.EqualTo(1800));
            Assert.That(CFEncounterRules.TreasureCopper(5, CFThreat.Severe), Is.EqualTo(20000));
            Assert.That(CFEncounterRules.TreasureCopper(20, CFThreat.Extreme), Is.EqualTo(9800000));
            Assert.That(CFEncounterRules.TreasureCopper(0, CFThreat.Low), Is.EqualTo(1300), "Below level 1 uses level 1.");
        });
    }

    [Test]
    public async Task EncountersNeverOverspendAndStayInLevelRange()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var level in new[] { 1, 2, 3, 5 })
            {
                foreach (var threat in new[] { CFThreat.Low, CFThreat.Moderate, CFThreat.Severe, CFThreat.Extreme })
                {
                    for (var i = 0; i < 25; i++)
                    {
                        var plan = Sites.PlanEncounter(Sites.CreaturesFor(Cave), threat, level, 4);
                        Assert.That(plan.Sum(c => XpOf(c.Id, level, c.Weak)), Is.LessThanOrEqualTo(CFEncounterRules.Budget(threat, 4)));
                        Assert.That(plan, Is.Not.Empty);
                        Assert.That(plan.All(c => LevelOf(c.Id) - level <= CFEncounterRules.MaxRelative(threat)),
                            $"A {threat} encounter at level {level} takes nothing above party level + {CFEncounterRules.MaxRelative(threat)}.");
                    }
                }
            }
        });
    }

    /// <summary>
    /// The budget follows the party's size: a party of two spends half a party of four's, and a party of six more.
    /// </summary>
    [Test]
    public async Task EncountersScaleWithTheParty()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var size in new[] { 1, 2, 3, 5, 6 })
            {
                for (var i = 0; i < 25; i++)
                {
                    var plan = Sites.PlanEncounter(Sites.CreaturesFor(Cave), CFThreat.Moderate, 1, size);
                    Assert.That(plan.Sum(c => XpOf(c.Id, 1, c.Weak)), Is.LessThanOrEqualTo(CFEncounterRules.Budget(CFThreat.Moderate, size)),
                        $"A moderate fight for {size} at level 1.");
                }
            }
        });
    }

    /// <summary>A treasure crate only takes what has a price, so an item without one would never be found.</summary>
    [Test]
    public async Task EveryLootAndArtItemHasAPrice()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var site in Server.ProtoMan.EnumeratePrototypes<CFAdventureSitePrototype>())
            {
                foreach (var id in Sites.LootOf(site.Loot.Concat(site.Art)).Keys)
                {
                    Assert.That(CFCoins.EntityPrice(Server.ProtoMan.Index(id)), Is.GreaterThan(0),
                        $"{site.ID}'s {id} has a price.");
                }
            }
        });
    }

    /// <summary>
    /// The loot tables flatten through their nesting: the common table's chances add up to one and favour potions,
    /// and every art object in the game is in the art table, so a new one only needs adding there.
    /// </summary>
    [Test]
    public async Task LootTablesFlattenThroughTheirNesting()
    {
        await Server.WaitAssertion(() =>
        {
            var common = Sites.LootOf(new[] { new ProtoId<EntityTablePrototype>("CFLootCommon") });
            var potions = Sites.LootOf(new[] { new ProtoId<EntityTablePrototype>("CFLootPotions") }).Keys;
            var bombs = Sites.LootOf(new[] { new ProtoId<EntityTablePrototype>("CFLootBombs") }).Keys;
            var art = Sites.LootOf(new[] { new ProtoId<EntityTablePrototype>("CFLootArtObjects") }).Keys
                .Select(id => id.Id)
                .ToHashSet();
            var allArt = Server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.ID.StartsWith("CFArt"))
                .Select(p => p.ID)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(common.Values.Sum(), Is.EqualTo(1).Within(0.001), "The chances of one pick add up to one.");
                Assert.That(potions.Sum(id => common[id]), Is.GreaterThan(bombs.Sum(id => common[id])),
                    "Potions are weighted above bombs.");
                Assert.That(allArt, Is.Not.Empty);
                Assert.That(art, Is.SupersetOf(allArt), "Every art object is in the art table.");
            });
        });
    }

    /// <summary>
    /// No adventure prototype is defined twice. A second copy overwrites the first without a word in some loads and
    /// fails others, so the guard is a plain read of the files.
    /// </summary>
    [Test]
    public async Task NoAdventurePrototypeIsDefinedTwice()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var seen = new Dictionary<string, string>();
            var twice = new List<string>();
            foreach (var file in resources.ContentFindFiles(new ResPath("/Prototypes/_CF/Adventure/")))
            {
                if (file.Extension != "yml")
                    continue;

                var kind = string.Empty;
                foreach (var line in resources.ContentFileReadAllText(file).Split('\n'))
                {
                    if (line.StartsWith("- type: "))
                        kind = line["- type: ".Length..].Trim();
                    else if (line.StartsWith("  id: ") && kind.Length > 0)
                    {
                        var key = $"{kind}:{line["  id: ".Length..].Trim()}";
                        if (!seen.TryAdd(key, file.ToString()))
                            twice.Add($"{key} in {file} and {seen[key]}");
                    }
                }
            }

            Assert.That(twice, Is.Empty);
        });
    }

    /// <summary>
    /// The Undead pool takes every undead monster by its trait, so a new undead needs no pool edited. Test creatures,
    /// thralls and the like never join that way.
    /// </summary>
    [Test]
    public async Task TheUndeadPoolTakesEveryUndeadByItsTrait()
    {
        await Server.WaitAssertion(() =>
        {
            var undead = Sites.Pool(new ProtoId<CFCreaturePoolPrototype>("Undead")).Select(id => id.Id).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(undead, Is.SupersetOf(new[]
                {
                    "CFMobZombieShambler", "CFMobPlagueZombie", "CFMobGhoulStalker", "CFMobSkeletalChampion",
                    "CFMobBoneHound", "CFMobShadow", "CFMobSkeletonguardMelee", "CFMobSkeletonguardRanged",
                }), "Every undead monster, those with the trait from a parent included.");
                Assert.That(undead, Does.Not.Contain("CFTestPoolUndead"), "A test creature never joins by trait.");
                Assert.That(undead, Does.Not.Contain("CFThrall"), "A Necromancer's thrall is no monster to meet.");
                Assert.That(undead, Does.Not.Contain("CFMobWolf"));
            });
        });
    }

    [Test]
    public async Task DungeonRosterIncludesTheNewWarbands()
    {
        await Server.WaitAssertion(() =>
        {
            var pool = Sites.Pool(new ProtoId<CFCreaturePoolPrototype>("DungeonDwellers"));
            Assert.That(pool.Select(id => id.Id), Is.SupersetOf(new[]
            {
                "CFGoblinCommando", "CFGoblinPyro", "CFGoblinWarChanter",
                "CFKoboldScout", "CFKoboldCavernMage", "CFHobgoblinArcher",
                "CFOrcScrapper", "CFOrcVeteran", "CFOrcCommander", "CFBandit", "CFBanditSlinger",
            }));
        });
    }

    [Test]
    public async Task PoolsIncludeAndExclude()
    {
        await Server.WaitAssertion(() =>
        {
            var mixed = Sites.Pool(new ProtoId<CFCreaturePoolPrototype>("CFTestPoolMixed")).Select(id => id.Id).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(mixed, Does.Contain("CFMobGiantFrog"), "What an included pool has.");
                Assert.That(mixed, Does.Contain("CFMobWolf"), "What it lists itself.");
                Assert.That(mixed, Does.Not.Contain("CFMobGiantRat"), "Less what it leaves out.");
            });
        });
    }

    /// <summary>Every site's pools come to real monsters, each a creature that dies at zero Hit Points.</summary>
    [Test]
    public async Task EverySiteHasMonstersToMeet()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var site in Server.ProtoMan.EnumeratePrototypes<CFAdventureSitePrototype>())
            {
                var creatures = Sites.CreaturesFor(site);
                Assert.That(creatures, Is.Not.Empty, $"{site.ID} has monsters.");
                foreach (var id in creatures)
                {
                    Assert.That(Server.ProtoMan.Index(id).TryComp(out CFCombatantComponent combat, SEntMan.ComponentFactory)
                        && combat.DiesAtZeroHp, $"{site.ID}'s {id} is a monster.");
                }
            }
        });
    }

    [Test]
    public async Task HighLevelPartiesAreNotGivenWorthlessCreatures()
    {
        await Server.WaitAssertion(() =>
            Assert.That(Sites.PlanEncounter(Sites.CreaturesFor(Cave), CFThreat.Severe, 15, 4), Is.Empty));
    }

    [Test]
    public async Task GeneratedSiteHasEncountersTreasureAndHazards()
    {
        var entrance = await Build(level: 1, size: 4, seed: 1234);

        await Server.WaitAssertion(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var map = xforms.GetMapId(entrance);

            var creatures = 0;
            var query = SEntMan.EntityQueryEnumerator<CFCombatantComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var combat, out var xform))
            {
                if (xform.MapID == map && combat.DiesAtZeroHp)
                    creatures++;
            }

            var gold = 0;
            var coins = SEntMan.EntityQueryEnumerator<CFCoinComponent, StackComponent, TransformComponent>();
            while (coins.MoveNext(out var coin, out var stack, out var xform))
            {
                if (xform.MapID == map)
                    gold += coin.Copper * stack.Count;
            }

            // Items from the loot and art pools count at their price: the crates hold the rest of the treasure as them.
            var loot = Sites.LootOf(Cave.Loot.Concat(Cave.Art)).Keys.Select(id => id.Id).ToHashSet();
            var crates = 0;
            var items = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (items.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID != map || meta.EntityPrototype is not { } proto)
                    continue;

                if (loot.Contains(proto.ID))
                    gold += CFCoins.EntityPrice(proto);
                else if (proto.ID == Cave.LootCrate.Id)
                    crates++;
            }

            var hazards = 0;
            var traps = SEntMan.EntityQueryEnumerator<CFHazardComponent, TransformComponent>();
            while (traps.MoveNext(out _, out var xform))
            {
                if (xform.MapID == map)
                    hazards++;
            }

            var encounters = Cave.Encounters.Count;
            Assert.That(creatures, Is.GreaterThanOrEqualTo(encounters), "One creature an encounter at least.");
            Assert.That(gold, Is.EqualTo(Cave.Encounters.Sum(threat => CFEncounterRules.TreasureCopper(1, threat))),
                "Coins and loot together are worth exactly the treasure of the encounters.");
            Assert.That(crates, Is.EqualTo(encounters), "Each encounter has its treasure crate.");
            Assert.That(hazards, Is.EqualTo(3));
        });
    }

    [TestCase(1)]
    [TestCase(77)]
    [TestCase(4096)]
    [TestCase(-512)]
    [TestCase(31337)]
    public async Task AnySeedGivesAUsableSite(int seed)
    {
        var entrance = await Build(level: 2, size: 3, seed: seed);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedTransformSystem>().GetMap(entrance), Is.Not.Null));
    }

    /// <summary>
    /// Real caves from the real layout: rock and stalagmites in all of them, water in most, and where a chasm
    /// cuts through, bridges over it. The pure shaper test checks that each stays in one piece.
    /// </summary>
    [Test]
    public async Task CavesAreDressedAndTheirChasmsBridged()
    {
        var totals = new Dictionary<string, int>();
        var dressed = 0;
        var wet = 0;
        const int caves = 6;
        for (var seed = 1; seed <= caves; seed++)
        {
            var entrance = await Build(level: 1, size: 4, seed: seed * 97);
            await Server.WaitAssertion(() =>
            {
                var map = SEntMan.System<SharedTransformSystem>().GetMapId(entrance);
                var counts = new Dictionary<string, int>();
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (xform.MapID == map && meta.EntityPrototype is { } proto)
                        counts[proto.ID] = counts.GetValueOrDefault(proto.ID) + 1;
                }

                foreach (var (id, count) in counts)
                {
                    totals[id] = totals.GetValueOrDefault(id) + count;
                }

                if (counts.GetValueOrDefault("FloraStalagmite") > 0)
                    dressed++;
                if (counts.GetValueOrDefault("FloorWaterEntity") > 0)
                    wet++;
                if (counts.GetValueOrDefault("FloorChasmEntity") > 0)
                    Assert.That(counts.GetValueOrDefault("CFBridgeWooden"), Is.GreaterThan(0), $"Seed {seed * 97}: a chasm has its bridge.");
            });
        }

        TestContext.Out.WriteLine(string.Join(", ", new[]
        {
            "FloraStalagmite", "CFRockSmall", "CFRockBig", "FloorWaterEntity", "FloorChasmEntity", "CFBridgeWooden",
            "CFWaterReeds", "CFWaterLilies", "CFSpiderWeb", "CFWallStone", "CFWallStoneIronOre",
        }.Select(id => $"{id} {totals.GetValueOrDefault(id)}")));

        Assert.Multiple(() =>
        {
            Assert.That(dressed, Is.EqualTo(caves), "Every cave has stalagmites.");
            Assert.That(wet, Is.GreaterThan(caves / 2), "Most caves have water.");
            Assert.That(totals.GetValueOrDefault("CFWallStoneIronOre"), Is.GreaterThan(0), "Some rock has ore in it.");
        });
    }

    /// <summary>
    /// Real caves get their mineshafts, miners' outposts and tombs, timbered, walled and furnished, and the way in is
    /// never one of them.
    /// </summary>
    [Test]
    public async Task CavesHaveMinesDugOffThem()
    {
        var totals = new Dictionary<string, int>();
        for (var seed = 1; seed <= 6; seed++)
        {
            var entrance = await Build(level: 1, size: 4, seed: seed * 131);
            await Server.WaitAssertion(() =>
            {
                var transform = SEntMan.System<SharedTransformSystem>();
                var map = transform.GetMapId(entrance);
                foreach (var (id, count) in CountOn(map))
                {
                    totals[id] = totals.GetValueOrDefault(id) + count;
                }

                // The entrance stands on the cave's own stone or earth, not a mine's planks or bricks.
                var grid = transform.GetGrid(entrance)!.Value;
                var tile = SEntMan.System<SharedMapSystem>().GetTileRef(grid, SEntMan.GetComponent<MapGridComponent>(grid), entrance);
                var floor = ((ContentTileDefinition) Server.ResolveDependency<ITileDefinitionManager>()[tile.Tile.TypeId]).ID;
                Assert.That(floor, Is.AnyOf("CFFloorBase", "CFFloorDirt"), $"Seed {seed * 131}: the way in is into the cave.");
            });
        }

        TestContext.Out.WriteLine(string.Join(", ", new[]
        {
            "CFMineShoring", "CFMineShoringBroken", "CFMineSign", "CFMineSignRight", "CFWallStoneGoldOre", "CFWallWooden",
            "CFWoodenDoor", "CFWoodenBed", "CFWorkbenchAnvil", "CFWallStonebrickOld", "CFWoodenDoorRandomLocked", "CFBaseTombstone",
        }.Select(id => $"{id} {totals.GetValueOrDefault(id)}")));

        Assert.Multiple(() =>
        {
            Assert.That(totals.GetValueOrDefault("CFMineSign") + totals.GetValueOrDefault("CFMineSignRight"), Is.GreaterThan(0),
                "Some cave has a mineshaft.");
            Assert.That(totals.GetValueOrDefault("CFWallWooden"), Is.GreaterThan(0), "Some cave has a miners' outpost.");
            Assert.That(totals.GetValueOrDefault("CFBaseTombstone"), Is.GreaterThan(0), "Some cave has a miner's tomb.");
        });
    }

    /// <summary>Every entity on the map by prototype, contents of crates included.</summary>
    private Dictionary<string, int> CountOn(MapId map)
    {
        var counts = new Dictionary<string, int>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out _, out var meta, out var xform))
        {
            if (xform.MapID == map && meta.EntityPrototype is { } proto)
                counts[proto.ID] = counts.GetValueOrDefault(proto.ID) + 1;
        }

        return counts;
    }

    /// <summary>
    /// Real dungeons: doors in the doorways, torches that find their walls and stay, furnished rooms, crates of odds
    /// and ends with something in them, and a treasure crate for each encounter.
    /// </summary>
    [Test]
    public async Task DungeonsHaveDoorsTorchesAndFurnishedRooms()
    {
        var dungeon = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Dungeon"));
        foreach (var seed in new[] { 5, 61, 977 })
        {
            var entrance = await Build(level: 2, size: 4, seed: seed, site: dungeon);
            var map = SEntMan.System<SharedTransformSystem>().GetMapId(entrance);
            Dictionary<string, int> before = default!;
            await Server.WaitPost(() => before = CountOn(map));

            // Wall mounts that find no wall delete themselves after three tries, half a second apart.
            await Pair.RunTicksSync((int) (Server.ResolveDependency<IGameTiming>().TickRate * 3));

            await Server.WaitAssertion(() =>
            {
                var after = CountOn(map);
                int Sum(Func<string, bool> match) => after.Where(kv => match(kv.Key)).Sum(kv => kv.Value);

                Assert.Multiple(() =>
                {
                    Assert.That(Sum(id => id.Contains("Door")), Is.GreaterThan(3), $"Seed {seed}: doors.");
                    Assert.That(before.GetValueOrDefault("CFWallmountTorchIgnited"), Is.GreaterThan(3), $"Seed {seed}: torches.");
                    Assert.That(after.GetValueOrDefault("CFWallmountTorchIgnited"), Is.EqualTo(before.GetValueOrDefault("CFWallmountTorchIgnited")),
                        $"Seed {seed}: every torch hangs on a wall and stays.");
                    Assert.That(Sum(id => id is "CFWoodenBed" or "CFTableWooden" or "CFTableWoodenRound" or "CFBarrelWater" or "CFBookshelfWoodenFilled"),
                        Is.GreaterThan(3), $"Seed {seed}: furnished rooms.");
                    Assert.That(Sum(id => id.EndsWith("Junk")), Is.GreaterThan(0), $"Seed {seed}: crates of odds and ends.");
                    Assert.That(Sum(id => id is "CFRation" or "CFFoodBread" or "CFCloth1" or "CFRope" or "CFCandle" or "CFTorch"
                            or "CFWoodenPlanks1" or "CFStoneBlock1" or "CFArrow" or "CFBone1" or "CFSteelBeerMug" or "CFWheat"),
                        Is.GreaterThan(0), $"Seed {seed}: the crates hold something.");
                    Assert.That(after.GetValueOrDefault(dungeon.LootCrate.Id) + after.GetValueOrDefault("CFWoodenChest"),
                        Is.EqualTo(dungeon.Encounters.Count), $"Seed {seed}: one treasure crate per encounter.");
                });
            });
        }
    }

    /// <summary>
    /// Real crypts: tombs or graves, candles, doors, the treasure in coffins (or a chapel's chest),
    /// and nothing waiting in them that is not from the crypt's own pool of undead.
    /// </summary>
    [Test]
    public async Task CryptsHaveTombsCoffinsAndTheirOwnDead()
    {
        var crypt = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Crypt"));
        HashSet<string> pool = default!;
        await Server.WaitPost(() => pool = Sites.CreaturesFor(crypt).Select(id => id.Id).ToHashSet());
        foreach (var seed in new[] { 8, 404 })
        {
            var entrance = await Build(level: 2, size: 4, seed: seed, site: crypt);
            await Server.WaitAssertion(() =>
            {
                var map = SEntMan.System<SharedTransformSystem>().GetMapId(entrance);
                var counts = CountOn(map);
                int Sum(Func<string, bool> match) => counts.Where(kv => match(kv.Key)).Sum(kv => kv.Value);

                var strangers = new List<string>();
                var query = SEntMan.AllEntityQueryEnumerator<CFCombatantComponent, MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var combat, out var meta, out var xform))
                {
                    if (xform.MapID == map && combat.DiesAtZeroHp && !SEntMan.HasComponent<CFDungeonCoreComponent>(uid)
                        && meta.EntityPrototype is { } proto && !pool.Contains(proto.ID))
                    {
                        strangers.Add(proto.ID);
                    }
                }

                Assert.Multiple(() =>
                {
                    Assert.That(Sum(id => id.Contains("Door")), Is.GreaterThan(3), $"Seed {seed}: doors.");
                    Assert.That(Sum(id => id is "CFSarcophagus" or "CFCrateDirtPitGraveFilled" or "CFCrateCoffinRemains"),
                        Is.GreaterThan(2), $"Seed {seed}: tombs, graves and coffins.");
                    Assert.That(Sum(id => id.StartsWith("CFCandle")), Is.GreaterThan(0), $"Seed {seed}: candles.");
                    Assert.That(counts.GetValueOrDefault("CFCrateCoffin") + counts.GetValueOrDefault("CFWoodenChest"),
                        Is.EqualTo(crypt.Encounters.Count), $"Seed {seed}: one treasure coffin per encounter.");
                    Assert.That(strangers, Is.Empty, $"Seed {seed}: only the crypt's own dead wait in it.");
                });
            });
        }
    }

    /// <summary>
    /// Real villages: buildings roofed, with doors and a well in the square, broken here and there, a tavern, a temple,
    /// a store and a workshop among them, and every encounter's treasure crate indoors, so the monsters wait inside.
    /// </summary>
    [Test]
    public async Task HamletsHaveRoofedHousesWithTheTreasureInside()
    {
        var houses = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("Houses"));
        foreach (var seed in new[] { 3, 250 })
        {
            var entrance = await Build(level: 1, size: 4, seed: seed, site: houses);
            await Server.WaitAssertion(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                var xforms = SEntMan.System<SharedTransformSystem>();
                var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
                var mapUid = xforms.GetMap(entrance)!.Value;
                var grid = SEntMan.GetComponent<MapGridComponent>(mapUid);
                var counts = CountOn(xforms.GetMapId(entrance));
                int Sum(Func<string, bool> match) => counts.Where(kv => match(kv.Key)).Sum(kv => kv.Value);

                var outdoors = new List<string>();
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (xform.MapUid != mapUid || xform.ParentUid != mapUid || meta.EntityPrototype?.ID != houses.LootCrate.Id)
                        continue;

                    var tile = maps.GetTileRef(mapUid, grid, xform.Coordinates).Tile;
                    var name = tileDefs[tile.TypeId].ID;
                    if (name is "CFFloorGrass" or "CFFloorCobblestone")
                        outdoors.Add(name);
                }

                Assert.Multiple(() =>
                {
                    Assert.That(Sum(id => id.StartsWith("CFRoof")), Is.GreaterThan(40), $"Seed {seed}: roofs.");
                    Assert.That(Sum(id => id.Contains("Door")), Is.GreaterThan(1), $"Seed {seed}: doors.");
                    Assert.That(counts.GetValueOrDefault("CFStoneWellBroken"), Is.EqualTo(1), $"Seed {seed}: the well.");
                    Assert.That(Sum(id => id.Contains("Frame") || id.EndsWith("Broken")), Is.GreaterThan(0), $"Seed {seed}: ruin.");
                    Assert.That(counts.GetValueOrDefault(houses.LootCrate.Id), Is.EqualTo(houses.Encounters.Count),
                        $"Seed {seed}: one treasure crate per encounter.");
                    Assert.That(outdoors, Is.Empty, $"Seed {seed}: every treasure crate is indoors.");
                    Assert.That(Sum(id => id is "CFTableWoodenCounter" or "CFTableWoodenBirchCounter"), Is.GreaterThan(2),
                        $"Seed {seed}: the tavern's bar and the shop's counter.");
                    Assert.That(counts.GetValueOrDefault("CFWorkbenchCooking"), Is.GreaterThan(0), $"Seed {seed}: a kitchen.");
                    Assert.That(Sum(id => id.StartsWith("CFWorkbench") && id != "CFWorkbenchCooking"), Is.GreaterThan(0),
                        $"Seed {seed}: a workshop.");
                    Assert.That(Sum(id => id.StartsWith("CFStatueAngel")), Is.GreaterThan(0), $"Seed {seed}: the temple's altar.");
                });
            });
        }
    }

    /// <summary>
    /// Real forests, green and snowy: trees, earth ridges with a cliff face, furnished clearings, and a treasure
    /// crate for each encounter.
    /// </summary>
    [TestCase("Forest", 4)]
    [TestCase("SnowForest", 31)]
    public async Task ForestsHaveTreesRidgesAndClearings(string id, int seed)
    {
        var forest = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>(id));
        var entrance = await Build(level: 2, size: 4, seed: seed, site: forest);
        await Server.WaitAssertion(() =>
        {
            var counts = CountOn(SEntMan.System<SharedTransformSystem>().GetMapId(entrance));
            int Sum(Func<string, bool> match) => counts.Where(kv => match(kv.Key)).Sum(kv => kv.Value);

            Assert.Multiple(() =>
            {
                Assert.That(Sum(e => e.StartsWith("CFFloraTree")), Is.GreaterThan(50), "Trees.");
                Assert.That(counts.GetValueOrDefault("CFWallDirt"), Is.GreaterThan(40), "Earth ridges.");
                Assert.That(Sum(e => e.StartsWith("CFCliff")), Is.GreaterThan(10), "A cliff along the ridges.");
                Assert.That(Sum(e => e is "CFBonfire" or "CFStatueGobRuinedVines" or "CFStatueGobRuined" or "CFBaseBoneRemains"
                    or "CFGatherableBloodFlower" or "CFGatherableDayflin" or "CFGatherableWildSage"), Is.GreaterThan(0),
                    "Furnished clearings.");
                Assert.That(counts.GetValueOrDefault(forest.LootCrate.Id), Is.EqualTo(forest.Encounters.Count),
                    "One treasure crate per encounter.");
            });
        });
    }

    /// <summary>Every slot of the dungeon and crypt atlases loads, and its slot is floor from edge to edge.</summary>
    [Test]
    public async Task RoomAtlasesLoadWithFloorInEverySlot()
    {
        await Server.WaitAssertion(() =>
        {
            var dungeon = SEntMan.System<DungeonSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var rooms = Server.ProtoMan.EnumeratePrototypes<DungeonRoomPrototype>()
                .Where(r => r.Tags.Contains("CFDungeonPrefab") || r.Tags.Contains("CFCryptPrefab"))
                .ToList();

            Assert.That(rooms, Has.Count.GreaterThanOrEqualTo(40), "Both atlases list their slots.");
            foreach (var room in rooms)
            {
                var map = maps.GetMapOrInvalid(dungeon.GetOrCreateTemplate(room));
                var grid = SEntMan.GetComponent<MapGridComponent>(map);
                for (var x = 0; x < room.Size.X; x++)
                {
                    for (var y = 0; y < room.Size.Y; y++)
                    {
                        Assert.That(maps.GetTileRef(map, grid, room.Offset + new Vector2i(x, y)).Tile.IsEmpty, Is.False,
                            $"{room.ID} has floor at {x},{y}.");
                    }
                }
            }
        });
    }

    /// <summary>A slot with nothing in it is never used; drawing something into it makes it a room the dungeon can take.</summary>
    [Test]
    public async Task ASlotIsUsedOnceSomethingIsMappedInIt()
    {
        await Server.WaitAssertion(() =>
        {
            var dungeon = SEntMan.System<DungeonSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var blank = Server.ProtoMan.EnumeratePrototypes<DungeonRoomPrototype>()
                .Where(r => r.Tags.Contains("CFDungeonPrefab"))
                .OrderBy(r => r.ID)
                .FirstOrDefault(r => !Sites.IsMapped(r));
            if (blank == null)
                Assert.Inconclusive("Every dungeon slot is mapped already.");

            Assert.That(Sites.PrefabRooms("CFDungeonPrefab"), Does.Not.Contain(blank), "A blank slot is not used.");

            var map = maps.GetMapOrInvalid(dungeon.GetOrCreateTemplate(blank!));
            var centre = (System.Numerics.Vector2) blank!.Offset + (System.Numerics.Vector2) blank.Size / 2f;
            var barrel = SEntMan.SpawnAttachedTo("CFBarrelWater", new EntityCoordinates(map, centre));
            try
            {
                Assert.That(Sites.PrefabRooms("CFDungeonPrefab"), Does.Contain(blank), "A slot with something in it is used.");
            }
            finally
            {
                SEntMan.DeleteEntity(barrel);
            }

            Assert.That(Sites.PrefabRooms("CFDungeonPrefab"), Does.Not.Contain(blank), "Emptied again, it is not.");
        });
    }

    /// <summary>
    /// A house mapped by hand in the village atlas, front to the south, is stamped into a village and turned to face its
    /// street: every one of its iron doors opens onto cobblestone.
    /// </summary>
    [Test]
    public async Task AHandMappedBuildingIsTurnedToFaceItsStreet()
    {
        var dungeon = SEntMan.System<DungeonSystem>();
        var maps = SEntMan.System<SharedMapSystem>();
        var drawn = new List<EntityUid>();
        DungeonRoomPrototype slot = default!;

        await Server.WaitPost(() =>
        {
            slot = Server.ProtoMan.Index(new ProtoId<DungeonRoomPrototype>("CFVillageHouse7x9a"));
            var map = maps.GetMapOrInvalid(dungeon.GetOrCreateTemplate(slot));
            var grid = SEntMan.GetComponent<MapGridComponent>(map);
            var doorX = slot.Size.X / 2;
            for (var x = 0; x < slot.Size.X; x++)
            {
                for (var y = 0; y < slot.Size.Y; y++)
                {
                    if (x != 0 && y != 0 && x != slot.Size.X - 1 && y != slot.Size.Y - 1)
                        continue;

                    var proto = y == 0 && x == doorX ? "CFIronDoor" : "CFWallStone";
                    drawn.Add(SEntMan.SpawnAttachedTo(proto, maps.GridTileToLocal(map, grid, slot.Offset + new Vector2i(x, y))));
                }
            }
        });

        try
        {
            var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("CFTestPrefabVillage"));
            var facings = new HashSet<Vector2i>();
            foreach (var seed in new[] { 21, 5, 88 })
            {
                var entrance = await Build(level: 1, size: 4, seed: seed, site: site);
                await Server.WaitAssertion(() =>
                {
                    var mapUid = SEntMan.System<SharedTransformSystem>().GetMap(entrance)!.Value;
                    var grid = SEntMan.GetComponent<MapGridComponent>(mapUid);
                    var tiles = Server.ResolveDependency<ITileDefinitionManager>();
                    var doors = new List<Vector2i>();
                    var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                    while (query.MoveNext(out _, out var meta, out var xform))
                    {
                        if (xform.MapUid == mapUid && meta.EntityPrototype?.ID == "CFIronDoor")
                            doors.Add(maps.TileIndicesFor(mapUid, grid, xform.Coordinates));
                    }

                    Assert.That(doors, Is.Not.Empty, $"Seed {seed}: the hand-mapped houses are stamped in.");
                    foreach (var door in doors)
                    {
                        var street = CFSiteTilesCardinal.Where(side =>
                            tiles[maps.GetTileRef(mapUid, grid, door + side).Tile.TypeId].ID == "CFFloorCobblestone").ToList();
                        Assert.That(street, Is.Not.Empty, $"Seed {seed}: the door at {door} opens onto the street.");
                        facings.UnionWith(street);
                    }
                });
            }

            Assert.That(facings, Has.Count.GreaterThanOrEqualTo(2), "Houses on different sides of the streets are turned differently.");
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                foreach (var uid in drawn)
                {
                    SEntMan.DeleteEntity(uid);
                }
            });
        }
    }

    private static readonly Vector2i[] CFSiteTilesCardinal = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    /// <summary>
    /// Each sky ruin site builds as a ruin: a shuttle grid with gravity, and every monster turned into a spawner, since
    /// mobs are never saved in a map.
    /// </summary>
    [TestCase("SkyRuinCave")]
    [TestCase("SkyRuinCrypt")]
    [TestCase("SkyRuinVillage")]
    public async Task ASiteBuildsAsAFloatingRuin(string id)
    {
        var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>(id));
        var maps = SEntMan.System<SharedMapSystem>();
        Task<Entity<MapGridComponent>?> job = default!;
        EntityUid map = default;
        await Server.WaitPost(() =>
        {
            map = maps.CreateMap(out var mapId, runMapInit: false);
            job = Sites.BuildRuin(site, 2, 3, mapId);
        });

        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        var grid = await job;
        await Server.WaitAssertion(() =>
        {
            Assert.That(grid, Is.Not.Null, $"{id} builds.");
            var monsters = 0;
            var spawners = 0;
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid != grid!.Value.Owner)
                    continue;

                if (SEntMan.HasComponent<CFCombatantComponent>(uid) && meta.EntityPrototype is { MapSavable: false })
                    monsters++;
                if (SEntMan.TryGetComponent(uid, out ConditionalSpawnerComponent spawner) && spawner.Prototypes.Count > 0)
                    spawners++;
            }

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<ShuttleComponent>(grid!.Value), "A ruin is a shuttle grid.");
                Assert.That(SEntMan.GetComponent<GravityComponent>(grid.Value).Enabled, "A ruin has gravity.");
                Assert.That(SEntMan.GetComponent<GravityComponent>(grid.Value).Inherent, "Its gravity is inherent, or stock turns it off as it loads.");
                Assert.That(SEntMan.HasComponent<CFIslandCliffsComponent>(grid.Value), "It gets a cliff round its rim when loaded.");
                Assert.That(SEntMan.HasComponent<RoofComponent>(grid.Value), "It has a roof of its own, over what its site roofs.");
                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(grid.Value), Is.False, "Stock's roof over the whole grid is gone.");
                Assert.That(monsters, Is.Zero, "No monster is left to be lost when the grid is saved.");
                Assert.That(spawners, Is.GreaterThan(0), "Each monster waits as a spawner.");
            });

            SEntMan.DeleteEntity(map);
        });
    }

    /// <summary>
    /// The ruins in Resources/Maps/_CF/Ruins load as grids into a round: shuttles with gravity and walls, and their
    /// spawners bring their monsters. The Sky Station's ruin group names only files that exist.
    /// </summary>
    [Test]
    public async Task SkyRuinsLoadWithTheirMonsters()
    {
        var resources = Server.ResolveDependency<IResourceManager>();
        var files = resources.ContentFindFiles(new ResPath("/Maps/_CF/Ruins/")).Where(f => f.Extension == "yml").ToList();
        Assert.That(files, Has.Count.GreaterThanOrEqualTo(3));

        await Server.WaitAssertion(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            foreach (var file in files)
            {
                var map = maps.CreateMap(out var mapId);
                Assert.That(loader.TryLoadGrid(mapId, file, out var grid), $"{file} loads as a grid.");

                var monsters = 0;
                var walls = 0;
                var query = SEntMan.AllEntityQueryEnumerator<TransformComponent>();
                while (query.MoveNext(out var uid, out var xform))
                {
                    if (xform.GridUid != grid!.Value.Owner)
                        continue;
                    if (SEntMan.TryGetComponent(uid, out CFCombatantComponent combat) && combat.DiesAtZeroHp)
                        monsters++;
                    if (SEntMan.HasComponent<WallComponent>(uid))
                        walls++;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(SEntMan.HasComponent<ShuttleComponent>(grid!.Value), $"{file} is a shuttle grid.");
                    Assert.That(walls, Is.GreaterThan(0), $"{file} has walls.");
                    Assert.That(monsters, Is.GreaterThan(0), $"{file}'s spawners bring its monsters.");
                });

                SEntMan.DeleteEntity(map);
            }

            var station = Server.ProtoMan.Index(new ProtoId<GameMapPrototype>("CFSkyStation"));
            var spawn = (GridSpawnComponent) station.Stations["SkyStation"].StationComponentOverrides["GridSpawn"].Component;
            var ruins = (GridSpawnGroup) spawn.Groups["ruins"];
            Assert.That(ruins.Paths, Is.Not.Empty);
            foreach (var path in ruins.Paths)
            {
                Assert.That(resources.ContentFileExists(path), $"The Sky Station's ruin {path} exists.");
            }
        });
    }

    /// <summary>
    /// A ruin keeps its gravity once loaded into a round (stock turns off any that is not inherent, having found no
    /// generator), and gets a cliff round its rim: every sky tile beside the island has a piece drawn on it, and each
    /// piece draws on sky, with the island on the side its sprite shows it.
    /// </summary>
    [Test]
    public async Task SkyRuinsLoadWithGravityAndACliffRoundTheRim()
    {
        var resources = Server.ResolveDependency<IResourceManager>();
        var files = resources.ContentFindFiles(new ResPath("/Maps/_CF/Ruins/")).Where(f => f.Extension == "yml").ToList();

        // Each piece's sprite offset, and the sides the island is on, unrotated (island_cliffs.yml).
        var pieces = new Dictionary<string, (Vector2i Offset, Vector2i[] Island)>
        {
            ["CFIslandCliff"] = (new Vector2i(0, -1), new[] { new Vector2i(0, 1) }),
            ["CFIslandCliffOuterCorner"] = (new Vector2i(1, -1), new[] { new Vector2i(-1, 1) }),
            ["CFIslandCliffInnerCorner"] = (new Vector2i(0, 1), new[] { new Vector2i(0, -1), new Vector2i(1, 0) }),
        };

        static Vector2i Turn(Vector2i offset, int turns)
        {
            for (var i = 0; i < turns; i++)
            {
                offset = new Vector2i(-offset.Y, offset.X);
            }

            return offset;
        }

        await Server.WaitAssertion(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            foreach (var file in files)
            {
                var map = maps.CreateMap(out var mapId);
                Assert.That(loader.TryLoadGrid(mapId, file, out var loaded), $"{file} loads as a grid.");
                var grid = loaded!.Value;

                var island = new HashSet<Vector2i>();
                var tiles = maps.GetAllTiles(grid, grid.Comp);
                while (tiles.MoveNext(out var tile))
                {
                    island.Add(tile.Value.GridIndices);
                }

                var drawn = new HashSet<Vector2i>();
                var wrong = new List<string>();
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var meta, out var xform))
                {
                    if (xform.GridUid != grid.Owner || meta.EntityPrototype is not { } proto || !pieces.TryGetValue(proto.ID, out var piece))
                        continue;

                    var host = maps.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates);
                    var turns = (int) Math.Round(xform.LocalRotation.Reduced().FlipPositive().Theta / (Math.PI / 2)) % 4;
                    var at = host + Turn(piece.Offset, turns);
                    drawn.Add(at);

                    if (!xform.Anchored || !island.Contains(host))
                        wrong.Add($"{proto.ID} at {host} does not stand on the island");
                    if (island.Contains(at))
                        wrong.Add($"{proto.ID} at {host} draws on floor at {at}");
                    foreach (var side in piece.Island)
                    {
                        if (!island.Contains(at + Turn(side, turns)))
                            wrong.Add($"{proto.ID} at {at} has no island to its {Turn(side, turns)}");
                    }
                }

                var bare = 0;
                var roofedRim = 0;
                var hasRoof = SEntMan.TryGetComponent(grid, out RoofComponent roof);
                foreach (var tile in island)
                {
                    var onRim = false;
                    foreach (var side in CFSiteTilesCardinal)
                    {
                        if (island.Contains(tile + side))
                            continue;

                        onRim = true;
                        if (!drawn.Contains(tile + side))
                            bare++;
                    }

                    if (onRim && hasRoof && roofs.IsRooved((grid.Owner, grid.Comp, roof), tile))
                        roofedRim++;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(SEntMan.GetComponent<GravityComponent>(grid).Enabled, $"{file} has gravity once loaded.");
                    Assert.That(drawn, Is.Not.Empty, $"{file} has a cliff round it.");
                    Assert.That(wrong, Is.Empty, $"{file}: {string.Join("; ", wrong.Take(5))}");
                    Assert.That(bare, Is.Zero, $"{file} has sky beside its island with no cliff drawn on it.");
                    Assert.That(hasRoof, $"{file} has a roof of its own, not stock's over the whole grid.");
                    Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(grid), Is.False, $"{file} lost stock's roof over the whole grid.");
                    Assert.That(roofedRim, Is.Zero, $"{file} keeps daylight on the edge of its island.");
                });

                SEntMan.DeleteEntity(map);
            }
        });
    }

    /// <summary>
    /// A site with <c>decals</c> is strewn with them once laid: some of each set, only decals from it, and each on a
    /// tile one of its layers allows.
    /// </summary>
    [TestCase("Cave")]
    [TestCase("Houses")]
    [TestCase("Forest")]
    [TestCase("SnowForest")]
    public async Task ASiteIsStrewnWithItsDecals(string id)
    {
        var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>(id));
        var entrance = await Build(level: 2, size: 4, seed: 5, site: site);

        await Server.WaitAssertion(() =>
        {
            var set = Server.ProtoMan.Index(site.Decals!.Value);
            var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
            var maps = SEntMan.System<SharedMapSystem>();

            // For each decal, the tiles it may lie on: null where some layer with it takes any tile.
            var allowed = new Dictionary<string, HashSet<string>>();
            foreach (var layer in set.Layers)
            {
                foreach (var decal in layer.Decals)
                {
                    if (allowed.TryGetValue(decal, out var tiles) && tiles == null)
                        continue;

                    if (layer.Tiles.Count == 0)
                        allowed[decal] = null;
                    else
                        (allowed.TryGetValue(decal, out var known) ? known : allowed[decal] = new HashSet<string>())
                            .UnionWith(layer.Tiles.Select(t => t.Id));
                }
            }

            var gridUid = entrance.EntityId;
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);

            // Decals are kept on chunk entities of the grid.
            var count = 0;
            var wrong = new List<string>();
            var chunks = SEntMan.AllEntityQueryEnumerator<ChunkEntityComponent, DecalChunkComponent>();
            while (chunks.MoveNext(out var chunkOwner, out var chunk, out var decals))
            {
                if (chunk.Root != gridUid)
                    continue;

                foreach (var decal in decals.Decals.Values)
                {
                    count++;
                    if (!allowed.TryGetValue(decal.Id, out var tiles))
                    {
                        wrong.Add($"{decal.Id} is not in {set.ID}");
                        continue;
                    }

                    var index = new Vector2i((int) MathF.Round(decal.Coordinates.X), (int) MathF.Round(decal.Coordinates.Y));
                    var tile = tileDefs[maps.GetTileRef(gridUid, grid, index).Tile.TypeId].ID;
                    if (tiles != null && !tiles.Contains(tile))
                        wrong.Add($"{decal.Id} lies on {tile} at {index}");
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(count, Is.GreaterThan(20), $"{id} is strewn with decals.");
                Assert.That(wrong, Is.Empty, string.Join("; ", wrong.Take(5)));
            });
        });
    }

    /// <summary>
    /// A cave, dungeon or crypt is roofed over its floor and walls, so the daylight and weather of the planet it stands
    /// on stay out, and the ground round it is not. A village is open to the sky.
    /// </summary>
    [TestCase("Cave", true)]
    [TestCase("Dungeon", true)]
    [TestCase("Crypt", true)]
    [TestCase("Houses", false)]
    public async Task ADarkSiteIsRoofedOver(string id, bool roofed)
    {
        var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>(id));
        var entrance = await Build(level: 2, size: 4, seed: 9, site: site);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var roofs = SEntMan.System<SharedRoofSystem>();
            var gridUid = entrance.EntityId;
            var grid = SEntMan.GetComponent<MapGridComponent>(gridUid);
            var hasRoof = SEntMan.TryGetComponent(gridUid, out RoofComponent roof);
            bool Rooved(Vector2i tile) => hasRoof && roofs.IsRooved((gridUid, grid, roof), tile);

            var floor = 0;
            var open = new List<Vector2i>();
            var tiles = maps.GetAllTiles(gridUid, grid);
            while (tiles.MoveNext(out var tile))
            {
                floor++;
                if (!Rooved(tile.Value.GridIndices))
                    open.Add(tile.Value.GridIndices);
            }

            var walls = 0;
            var openWalls = 0;
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.GridUid != gridUid || meta.EntityPrototype?.ID != site.Wall.Id)
                    continue;

                walls++;
                if (!Rooved(maps.TileIndicesFor(gridUid, grid, xform.Coordinates)))
                    openWalls++;
            }

            var at = maps.TileIndicesFor(gridUid, grid, entrance);
            Assert.Multiple(() =>
            {
                if (roofed)
                {
                    Assert.That(walls, Is.GreaterThan(0), $"{id} has its walls.");
                    Assert.That(Rooved(at), $"{id} is roofed where the party comes in.");
                    Assert.That(openWalls, Is.Zero, $"{id}'s walls are under the roof too, or they would stand in daylight.");
                    Assert.That(open, Is.Empty, $"{id} stands alone on its map, so every tile of it is roofed: {string.Join(", ", open.Take(5))}");
                }
                else
                {
                    Assert.That(open.Count, Is.EqualTo(floor), $"{id} is open to the sky.");
                }
            });
        });
    }

    /// <summary>A room mapped by hand is stamped into the dungeon, its own floor and all.</summary>
    [Test]
    public async Task AHandMappedRoomIsStampedIn()
    {
        var site = Server.ProtoMan.Index(new ProtoId<CFAdventureSitePrototype>("CFTestPrefabDungeon"));
        var entrance = await Build(level: 1, size: 4, seed: 12, site: site);

        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var mapUid = SEntMan.System<SharedTransformSystem>().GetMap(entrance)!.Value;
            var grid = SEntMan.GetComponent<MapGridComponent>(mapUid);
            var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();

            var stock = 0;
            var tiles = maps.GetAllTiles(mapUid, grid);
            while (tiles.MoveNext(out var tile))
            {
                if (!tileDefs[tile.Value.Tile.TypeId].ID.StartsWith("CF"))
                    stock++;
            }

            Assert.That(stock, Is.GreaterThan(0), "The salvage room's own floor is laid in the dungeon.");
        });
    }

    [Test]
    public async Task GeneratedMapsAreBreathableSky()
    {
        var entrance = await Build(level: 1, size: 4, seed: 99);

        await Server.WaitAssertion(() =>
        {
            var map = SEntMan.System<SharedTransformSystem>().GetMap(entrance);
            Assert.That(map, Is.Not.Null);

            var atmosphere = SEntMan.GetComponent<MapAtmosphereComponent>(map!.Value);
            var air = atmosphere.Mixture;
            Assert.Multiple(() =>
            {
                Assert.That(atmosphere.Space, Is.False, "CF is sky, not space.");
                Assert.That(air.Immutable);
                Assert.That(air.Temperature, Is.EqualTo(288.15f).Within(0.001f));
                Assert.That(air.GetMoles(Gas.Oxygen), Is.EqualTo(21.824879f).Within(0.001f));
                Assert.That(air.GetMoles(Gas.Nitrogen), Is.EqualTo(82.10312f).Within(0.001f));
                Assert.That(SEntMan.GetComponent<ParallaxComponent>(map.Value).Parallax, Is.EqualTo("Sky"));
            });
        });
    }

    [Test]
    public async Task RiftOpensIntoATwoWayPortal()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        Entity<CFAdventureRiftComponent> rift = default;
        EntityUid hero = default;
        Task<bool> job = default!;

        await Server.WaitPost(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFAdventureRift", map.Local(0, 0));
            rift = (uid, SEntMan.GetComponent<CFAdventureRiftComponent>(uid));
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            job = Sites.Open(rift, hero);
        });

        for (var i = 0; i < 600 && !job.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        Assert.That(await job, "The rift should open.");
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(rift), "The sealed rift is replaced.");

            var portals = new List<EntityUid>();
            var query = SEntMan.EntityQueryEnumerator<PortalComponent, LinkedEntityComponent>();
            while (query.MoveNext(out var uid, out _, out var link))
            {
                if (link.LinkedEntities.Count > 0
                    && SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "CFAdventurePortal")
                {
                    portals.Add(uid);
                }
            }

            Assert.That(portals, Has.Count.EqualTo(2));
            var xforms = SEntMan.System<SharedTransformSystem>();
            Assert.That(xforms.GetMapId(portals[0]), Is.Not.EqualTo(xforms.GetMapId(portals[1])), "It leads to another map.");
        });
    }
}
