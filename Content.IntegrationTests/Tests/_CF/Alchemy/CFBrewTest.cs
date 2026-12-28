using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Alchemy;
using Content.Server.CF.Character;
using Content.Server.CF.Temperature;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.Harvest;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Surfaces;
using Content.Shared.CF.Traits;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Placeable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>
/// Alchemy on shared reagents: herbs and monster parts refine into essences, brews come together from them anywhere but
/// steadily only in a cauldron, and an empty vial bottles a dose as the real item.
/// </summary>
[TestFixture]
[TestOf(typeof(CFBrewSystem))]
[TestOf(typeof(CFCauldronSystem))]
[TestOf(typeof(CFBottlingSystem))]
public sealed class CFBrewTest : GameTest
{
    private const string Minor = "CFHealingPotionMinor";
    private const string Vital = "CFVitalEssence";
    private const string Spoiled = "CFSpoiledBrew";

    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBrewTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFBrewTestHero
  id: CFBrewTestEnemy
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  id: CFBrewTestFlask
  components:
  - type: Solution
    id: flask
    solution:
      maxVol: 100
  - type: DrainableSolution
    solution: flask
";

    private CFDevMap _map = default!;

    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    private CFSurfaceLiquidSystem Liquids => SEntMan.System<CFSurfaceLiquidSystem>();

    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private string Proto(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;

    private float Amount(EntityUid uid, string solution, string reagent)
    {
        Assert.That(Solutions.TryGetSolution(uid, solution, out _, out var found));
        return found!.GetTotalPrototypeQuantity(reagent).Float();
    }

    /// <summary>The makings of 15 units of minor healing.</summary>
    private static Solution Makings()
    {
        var solution = new Solution();
        solution.AddReagent(Vital, FixedPoint2.New(16));
        solution.AddReagent("Ethanol", FixedPoint2.New(4));
        solution.AddReagent("Water", FixedPoint2.New(8));
        return solution;
    }

    private EntityUid Spill(EntityCoordinates at, Solution solution)
    {
        SEntMan.System<SharedPuddleSystem>().TrySpillAt(at, solution, out var puddle, sound: false);
        return puddle;
    }

    private int Copper(string proto)
    {
        return Server.ProtoMan.Index<EntityPrototype>(proto).TryComp(out CFItemPriceComponent price, SEntMan.ComponentFactory) ? price.Copper : 0;
    }

    private Dictionary<string, ReactionPrototype> Brews()
    {
        var brews = new Dictionary<string, ReactionPrototype>();
        foreach (var reaction in Server.ProtoMan.EnumeratePrototypes<ReactionPrototype>())
        {
            if (reaction.Effects.OfType<CFBrewed>().Any())
                brews[reaction.Products.Keys.Single()] = reaction;
        }

        return brews;
    }

    /// <summary>What a unit costs to make: refined essences and elements, or the brew it is itself made from.</summary>
    private static float Cost(string reagent, Dictionary<string, ReactionPrototype> brews)
    {
        if (reagent == "Water")
            return 0f;

        if (reagent == CFEssenceRules.Aether)
            return CFEssenceRules.CopperPerAether;

        if (!brews.TryGetValue(reagent, out var brew))
            return CFEssenceRules.CopperPerUnit;

        return brew.Reactants.Sum(r => r.Value.Amount.Float() * Cost(r.Key, brews)) / brew.Products[reagent].Float();
    }

    /// <summary>The user's rule: the makings of a potion cost about half of what the potion sells for.</summary>
    [Test]
    public async Task EveryBrewBottlesAndItsMakingsCostAboutHalf()
    {
        await Server.WaitAssertion(() =>
        {
            var brews = Brews();
            var bottled = new HashSet<string>();
            Assert.Multiple(() =>
            {
                foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<CFBottledBrewComponent>(out var brew, SEntMan.ComponentFactory) || proto.ID.Contains("Test"))
                        continue;

                    Assert.That(bottled.Add(brew.Reagent), $"{proto.ID}: another item already bottles {brew.Reagent}.");
                    Assert.That(brews, Does.ContainKey(brew.Reagent.Id), $"{proto.ID} cannot be brewed.");
                    if (!brews.ContainsKey(brew.Reagent))
                        continue;

                    var price = Copper(proto.ID);
                    Assert.That(Cost(brew.Reagent, brews) * CFBrewSystem.Dose.Float(), Is.InRange(price * 0.4f, price * 0.6f), $"{proto.ID}, price {price}");
                }

                Assert.That(bottled, Is.EquivalentTo(brews.Keys), "Every brew is some item once bottled.");
                foreach (var (id, brew) in brews)
                {
                    Assert.That(brew.Effects.OfType<CFBrewed>().Single().Reaction.Id, Is.EqualTo(brew.ID), id);
                    Assert.That(brew.MinimumTemperature, Is.LessThanOrEqualTo(new CFCauldronComponent().BrewTemperature), id);
                }
            });
        });
    }

    [Test]
    public async Task HerbsGiveWhatTheyCostAndCoverEveryMaking()
    {
        await Server.WaitAssertion(() =>
        {
            var given = new HashSet<string> { "Water" };
            Assert.Multiple(() =>
            {
                foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<CFRefinableComponent>(out var refinable, SEntMan.ComponentFactory))
                        continue;

                    given.UnionWith(refinable.Yields.Keys.Select(k => k.Id));
                    var worth = refinable.Yields.Sum(y => y.Value.Float() * (y.Key == CFEssenceRules.Aether ? 100 : 10));
                    Assert.That(worth, Is.EqualTo(Copper(proto.ID)).Within(0.1f), proto.ID);
                }

                var brews = Brews();
                foreach (var brew in brews.Values)
                {
                    foreach (var reactant in brew.Reactants.Keys)
                    {
                        Assert.That(given.Contains(reactant) || brews.ContainsKey(reactant), $"{brew.ID}: no herb gives {reactant}.");
                    }
                }
            });
        });
    }

    private async Task<EntityUid> CauldronOnAFire(params string[] ingredients)
    {
        EntityUid fire = default;
        EntityUid cauldron = default;
        await Server.WaitAssertion(() =>
        {
            fire = SEntMan.SpawnAttachedTo("CFFurnace", _map.Local(1, 0));
            var fuel = SEntMan.SpawnAttachedTo("CFWoodenPlanks10", _map.Local(2, 0));
            Assert.That(SEntMan.System<CFFireplaceSystem>().TryFeed((fire, SEntMan.GetComponent<CFFireplaceComponent>(fire)), fuel, null));
            cauldron = SEntMan.SpawnAttachedTo("CFCauldron", _map.Local(1, 0));
            foreach (var ingredient in ingredients)
            {
                var item = SEntMan.SpawnAttachedTo(ingredient, _map.Local(2, 0));
                Assert.That(Containers.Insert(item, Containers.GetContainer(cauldron, "storagebase")), ingredient);
            }

            SEntMan.System<SharedPhysicsSystem>().WakeBody(cauldron);
        });
        return cauldron;
    }

    private void Pour(EntityUid vessel, string solution, string reagent, float amount)
    {
        Assert.That(Solutions.TryGetSolution(vessel, solution, out var soln, out _));
        Assert.That(Solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(amount), out _));
    }

    /// <summary>Herbs to potion: five sages and a silver needle hold 19 vital essence and 5 ethanol.</summary>
    [Test]
    public async Task ACauldronBoilsHerbsDownAndBrewsWithNoLoss()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var cauldron = await CauldronOnAFire("CFWildSage", "CFWildSage", "CFWildSage", "CFWildSage", "CFWildSage", "CFSilverNeedle");
        await Server.WaitAssertion(() => Pour(cauldron, "cauldron", "Water", 8));
        await RunSeconds(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Amount(cauldron, "cauldron", Vital), Is.GreaterThan(0f), "It boils the herbs down first.");
            Assert.That(Amount(cauldron, "cauldron", Minor), Is.Zero, "And nothing reacts while it is cold.");
        });

        await RunSeconds(60f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Containers.GetContainer(cauldron, "storagebase").ContainedEntities, Is.Empty);
            Assert.That(Amount(cauldron, "cauldron", Minor), Is.EqualTo(15f).Within(0.1f), "8 water is enough for 15 units.");
            Assert.That(Amount(cauldron, "cauldron", Spoiled), Is.Zero);
        });
    }

    /// <summary>A bottle put in the pot is poured in, and with aether it becomes the next grade.</summary>
    [Test]
    public async Task ABottledPotionBrewsIntoTheNextGrade()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var cauldron = await CauldronOnAFire(Minor);
        await Server.WaitAssertion(() => Pour(cauldron, "cauldron", "CFAetherCatalyst", 4));
        await RunSeconds(40f);
        await Server.WaitAssertion(() =>
            Assert.That(Amount(cauldron, "cauldron", "CFHealingPotionLesser"), Is.EqualTo(15f).Within(0.1f)));
    }

    [Test]
    public async Task OutsideACauldronAThirdSpoils()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid flask = default;
        await Server.WaitAssertion(() =>
        {
            flask = SEntMan.SpawnAttachedTo("CFBrewTestFlask", _map.Local(0, 0));
            Assert.That(Solutions.TryGetSolution(flask, "flask", out var soln, out _));
            Assert.That(Solutions.TryAddSolution(soln!.Value, Makings()));
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Amount(flask, "flask", Minor), Is.EqualTo(10f).Within(0.1f));
            Assert.That(Amount(flask, "flask", Spoiled), Is.EqualTo(5f).Within(0.1f));
        });
    }

    /// <summary>One mix in four bursts: 60 flasks round a creature miss it all with a chance of 3 in 100 million.</summary>
    [Test]
    public async Task MixingOutsideACauldronSometimesBursts()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            SEntMan.GetComponent<CFCombatantComponent>(hero).MaxHp = 1000;
            SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp = 1000;
            for (var i = 0; i < 60; i++)
            {
                var flask = SEntMan.SpawnAttachedTo("CFBrewTestFlask", _map.Local(0, 0));
                Solutions.TryGetSolution(flask, "flask", out var soln, out _);
                Solutions.TryAddSolution(soln!.Value, Makings());
            }
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(Hp(hero), Is.InRange(1000 - 60 * 4, 999)));
    }

    /// <summary>
    /// 60 mixes beside a crafter with the feat for one kind of brew: half the waste and no burst for that kind only.
    /// </summary>
    [TestCase("CFMagicalCrafting", true)]
    [TestCase("CFAlchemicalCrafting", false)]
    public async Task TheMatchingCraftingFeatSteadiesAMix(string feat, bool steady)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        EntityUid flask = default;
        await Server.WaitPost(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyFeat(hero, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(feat)));
            SEntMan.GetComponent<CFCombatantComponent>(hero).MaxHp = 1000;
            SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp = 1000;
            for (var i = 0; i < 60; i++)
            {
                flask = SEntMan.SpawnAttachedTo("CFBrewTestFlask", _map.Local(0, 0));
                Solutions.TryGetSolution(flask, "flask", out var soln, out _);
                Solutions.TryAddSolution(soln!.Value, Makings());
            }
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Amount(flask, "flask", Minor), Is.EqualTo(steady ? 12.5f : 10f).Within(0.1f));
            Assert.That(Hp(hero), steady ? Is.EqualTo(1000) : Is.LessThan(1000));
        });
    }

    /// <summary>Whoever pours is who counts, not a trained friend looking on.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ThePourersFeatCounts(bool trainedPours)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid into = default;
        await Server.WaitAssertion(() =>
        {
            var trained = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyFeat(trained, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFMagicalCrafting")));
            var other = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            into = SEntMan.SpawnAttachedTo("CFBrewTestFlask", _map.Local(0, 0));
            var from = SEntMan.SpawnAttachedTo("CFBrewTestFlask", _map.Local(0, 0));
            Pour(from, "flask", Vital, 16);
            Pour(into, "flask", "Ethanol", 4);
            Pour(into, "flask", "Water", 8);
            Solutions.TryGetSolution(from, "flask", out var source, out _);
            Solutions.TryGetSolution(into, "flask", out var target, out _);
            SEntMan.System<SolutionTransferSystem>().Transfer(new SolutionTransferData(trainedPours ? trained : other, from, source!.Value, into, target!.Value, FixedPoint2.New(16)));
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
            Assert.That(Amount(into, "flask", Minor), Is.EqualTo(trainedPours ? 12.5f : 10f).Within(0.1f)));
    }

    /// <summary>Real clicks: the vial fills from the floor, and one from a pot rather than going in its storage.</summary>
    [Test]
    public async Task AnEmptyVialBottlesADoseFromAPuddleAndACauldron()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));

            string Click(EntityUid target)
            {
                var vial = SEntMan.SpawnAttachedTo("CFEmptyVial", _map.Local(0, 0));
                Assert.That(hands.TryPickupAnyHand(hero, vial, checkActionBlocker: false));
                interaction.InteractUsing(hero, vial, target, SEntMan.GetComponent<TransformComponent>(target).Coordinates, checkCanInteract: false, checkCanUse: false);
                var held = hands.EnumerateHeld(hero).Single();
                var id = Proto(held);
                SEntMan.DeleteEntity(held);
                return id;
            }

            var puddle = Spill(_map.Local(1, 0), new Solution(Minor, FixedPoint2.New(20)));
            Assert.That(Click(puddle), Is.EqualTo(Minor));
            Assert.That(Liquids.Amount(puddle, Minor).Float(), Is.EqualTo(5f).Within(0.01f));
            Assert.That(Click(puddle), Is.EqualTo("CFEmptyVial"), "5 units are not a dose.");

            var cauldron = SEntMan.SpawnAttachedTo("CFCauldron", _map.Local(1, 0));
            Pour(cauldron, "cauldron", "CFAlchemistsFireLesser", 15);
            Assert.That(Click(cauldron), Is.EqualTo("CFAlchemistsFireLesser"));
        });
    }

    /// <summary>A bomb that broke, or a potion, must not be scooped up again for free.</summary>
    [Test]
    public async Task ABrokenFlaskCannotBeBottledAgain()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var brews = Brews();
                foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (!proto.Abstract && proto.TryComp<CFShatterComponent>(out var shatter, SEntMan.ComponentFactory) && shatter.Reagent is { } reagent)
                        Assert.That(brews.ContainsKey(reagent), Is.False, proto.ID);
                }
            });
        });
    }

    [Test]
    public async Task QuickAlchemyItemsAreNoBrews()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            var made = SEntMan.System<CFQuickAlchemySystem>().Make(hero, "CFElixirOfLifeMinor", null, false);
            Assert.That(SEntMan.System<CFRefiningSystem>().Yields(made!.Value, bottles: true), Is.Null, "A cauldron would make it a lasting one.");
        });
    }

    [Test]
    public async Task ABrewOnTheFloorHealsTheFirstHurtCreatureEvenAnEnemy()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid enemy = default;
        EntityUid puddle = default;
        await Server.WaitPost(() =>
        {
            puddle = Spill(_map.Local(1, 0), new Solution(Minor, FixedPoint2.New(15)));
            enemy = SEntMan.SpawnAttachedTo("CFBrewTestEnemy", _map.Local(1, 0));
        });

        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hp(enemy), Is.InRange(51, 58), "1d8 once, standing.");
            Assert.That(Liquids.Amount(puddle, Minor).Float(), Is.Zero);
        });
    }

    [Test]
    public async Task AMortarKeepsWhatItGrindsInItsBowl()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid mortar = default;
        EntityUid rose = default;
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            mortar = SEntMan.SpawnAttachedTo("CFMortarAndPestle", _map.Local(1, 0));
            rose = SEntMan.SpawnAttachedTo("CFBloodFlower", _map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, rose, checkActionBlocker: false));
            SEntMan.System<SharedInteractionSystem>().InteractUsing(hero, rose, mortar, SEntMan.GetComponent<TransformComponent>(mortar).Coordinates, checkCanInteract: false, checkCanUse: false);
        });

        await RunSeconds(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(rose));
            Assert.That(Amount(mortar, "mortar", "CFPyroExtract"), Is.EqualTo(4f));
            Assert.That(Amount(mortar, "mortar", "Sulfur"), Is.EqualTo(2f));
        });
    }

    [TestCase("CFMobSkeletonguardMelee", "CFShadowSuspension")]
    [TestCase("CFMobBoar", Vital)]
    public async Task HarvestedPartsHoldTheMonstersEssence(string monster, string essence)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFBrewTestHero", _map.Local(0, 0));
            var body = SEntMan.SpawnAttachedTo(monster, _map.Local(2, 0));
            var level = SEntMan.GetComponent<CFCombatantComponent>(body).Level;
            var parts = SEntMan.System<CFHarvestSystem>().Harvest(hero, (body, SEntMan.GetComponent<CFHarvestableComponent>(body)), CFDegree.Success)
                .Single(p => Proto(p) == "CFMonsterParts");
            var yields = SEntMan.GetComponent<CFRefinableComponent>(parts).Yields;
            Assert.Multiple(() =>
            {
                Assert.That(yields, Does.ContainKey(new ProtoId<ReagentPrototype>(essence)));
                Assert.That(SEntMan.GetComponent<CFMonsterPartComponent>(parts).Level, Is.EqualTo(level));
                Assert.That(SEntMan.GetComponent<CFPartsValueComponent>(parts).CopperPerUnit, Is.GreaterThanOrEqualTo(CFHarvestRules.Value(level) / 2 - 1));
            });
        });
    }
}

/// <summary>The essence rules alone, with no game.</summary>
[TestFixture]
[TestOf(typeof(CFEssenceRules))]
public sealed class CFEssenceRulesTest
{
    [Test]
    public void EssenceFollowsTraitsThenAttacksAndIsWorthTheParts()
    {
        var fire = new HashSet<ProtoId<CFTraitPrototype>> { "Undead", "Fire" };
        var none = new HashSet<ProtoId<CFTraitPrototype>> { "Animal" };
        var burning = CFEssenceRules.Yields(fire, new[] { "Slashing" }, 3, 1000);
        Assert.Multiple(() =>
        {
            Assert.That(burning.Keys.Select(k => k.Id), Is.EquivalentTo(new[] { "CFPyroExtract", "Sulfur", "Phosphorus", "CFAetherCatalyst" }));
            Assert.That(burning["CFAetherCatalyst"].Float(), Is.EqualTo(4f).Within(0.01f), "40% of the worth from level 3.");
            Assert.That(burning["CFPyroExtract"].Float(), Is.EqualTo(48f).Within(0.11f));
            Assert.That(CFEssenceRules.Yields(none, new[] { "Piercing", "acid" }, 1, 100).ContainsKey("CFAcid"));
            Assert.That(CFEssenceRules.Yields(none, new[] { "Piercing" }, 1, 100).Single().Key.Id, Is.EqualTo("CFVitalEssence"));
        });
    }
}
