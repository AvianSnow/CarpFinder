using Content.Client.CF.Character;
using Content.Client.CF.Shop;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Shop;

/// <summary>Which of the merchant shop's filters lists an item, and that what players ask for can be bought.</summary>
[TestFixture]
[TestOf(typeof(CFShopView))]
public sealed class CFShopCategoryTest : GameTest
{
    private static readonly EntProtoId Rapier = "CFRapier";

    [TestCase("Dwarf", "CFDwarvenWeaponFamiliarity", "CFBattleAxe", "")]
    [TestCase("Dwarf", "CFDwarvenWeaponFamiliarity", "CFClanDagger", "Dwarf")]
    [TestCase("Goblin", "CFGoblinWeaponFamiliarity", "CFDogslicer", "Goblin")]
    public async Task FamiliarityAgreesBetweenLoadoutAndMerchant(string ancestry, string feat, string id, string trait)
    {
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(id);
            var factory = Client.ResolveDependency<IComponentFactory>();
            var build = new CFCharacterBuildData { AncestryFeat = new ProtoId<CFFeatPrototype>(feat), Level = 1 };
            var lobby = CFShopFamiliarity.ForBuild(Client.ProtoMan, build, ancestry);
            var listing = CFShopView.ToListing(proto, "StartingGear", factory);
            Assert.That(lobby.Matches(listing));

            var combat = new CFCombatantComponent();
            if (trait.Length > 0)
                combat.FamiliarWeaponTraits.Add(trait);
            else
                combat.FamiliarWeapons.Add(id);
            var merchant = CFShopFamiliarity.ForCharacter(combat);
            Assert.That(merchant.Matches(CFShopView.ToListing(proto, factory: factory)));
            var other = CFShopView.ToListing(Client.ProtoMan.Index(Rapier), factory: factory);
            Assert.That(merchant.Matches(other), Is.False);
            Assert.That(lobby.Matches(other), Is.False);
        });
    }

    [TestCase("CFRapier", CFRarity.Common)]
    [TestCase("CFClanDagger", CFRarity.Uncommon)]
    [TestCase("CFDogslicer", CFRarity.Uncommon)]
    public async Task GearAndLoadoutListingsKeepTheWeaponsRarity(string id, CFRarity expected)
    {
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(id);
            var factory = Client.ResolveDependency<IComponentFactory>();
            var merchant = CFShopView.ToListing(proto, factory: factory);
            var lobby = CFShopView.ToListing(proto, "StartingGear", factory);
            Assert.That(merchant.Rarity, Is.EqualTo(expected));
            Assert.That(lobby.Rarity, Is.EqualTo(expected));
            Assert.That(lobby.Icon, Is.EqualTo(id));
            Assert.That(lobby.Id, Is.EqualTo("StartingGear"));
            Assert.That(lobby.CostCopper, Is.EqualTo(merchant.CostCopper));
        });
    }

    [TestCase("CFArtPaintingCandle", CFShopCategory.Treasure)]
    [TestCase("CFArtFigurineHuman", CFShopCategory.Treasure)]
    [TestCase("CFHumanPlushie", CFShopCategory.Fun)]
    // A plushie that is also a drink, and one that is also a bag.
    [TestCase("CFDwarfPlushie", CFShopCategory.Fun)]
    [TestCase("CFGoblinPlushie", CFShopCategory.Fun)]
    [TestCase("CFArrow", CFShopCategory.Ammunition)]
    [TestCase("CFBolt", CFShopCategory.Ammunition)]
    [TestCase("CFFirearmRound", CFShopCategory.Ammunition)]
    [TestCase("CFQuiverFilled", CFShopCategory.Ammunition)]
    [TestCase("CFBoltCaseFilled", CFShopCategory.Ammunition)]
    [TestCase("CFFirearmRoundPouchFilled", CFShopCategory.Ammunition)]
    // Raw materials are treasure to the cleanup, and materials to the shop.
    [TestCase("CFIronBar1", CFShopCategory.Material)]
    [TestCase("CFThievesToolkit", CFShopCategory.Kit)]
    [TestCase("CFHealersToolkit", CFShopCategory.Kit)]
    [TestCase("CFAlchemistsToolkit", CFShopCategory.Kit)]
    [TestCase("CFDisguiseKit", CFShopCategory.Kit)]
    [TestCase("CFAdventurersKit", CFShopCategory.Kit)]
    [TestCase("CFFormulaThievesToolkit", CFShopCategory.Book)]
    [TestCase("CFFormulaBookTools", CFShopCategory.Book)]
    [TestCase("CFFormulaBookAlchemy", CFShopCategory.Book)]
    [TestCase("CFHealingPotionMinor", CFShopCategory.Potion)]
    [TestCase("CFElixirOfLifeMinor", CFShopCategory.Alchemist)]
    [TestCase("CFAntidoteLesser", CFShopCategory.Alchemist)]
    [TestCase("CFGiantCentipedeVenom", CFShopCategory.Alchemist)]
    [TestCase("CFGreaseFlask", CFShopCategory.Alchemist)]
    [TestCase("CFSmokeBallLesser", CFShopCategory.Alchemist)]
    [TestCase("CFAcidFlaskLesser", CFShopCategory.Bomb)]
    [TestCase("CFSendingStone", CFShopCategory.Magical)]
    [TestCase("CFResurrectionGem", CFShopCategory.Magical)]
    [TestCase("CFRuneItemStriking", CFShopCategory.Magical)]
    [TestCase("CFSpellPageHeal", CFShopCategory.Magical)]
    [TestCase("CFImplementWand", CFShopCategory.Equipment)]
    [TestCase("CFClothingColdWeather", CFShopCategory.Clothing)]
    [TestCase("CFClothingDesert", CFShopCategory.Clothing)]
    [TestCase("CFClothingCommonShoes", CFShopCategory.Clothing)]
    [TestCase("CFClothingCommonOutfit", CFShopCategory.Clothing)]
    [TestCase("CFFlour", CFShopCategory.Ingredient)]
    [TestCase("CFCotton", CFShopCategory.Ingredient)]
    [TestCase("CFWheat", CFShopCategory.Ingredient)]
    [TestCase("CFWildSage", CFShopCategory.Ingredient)]
    [TestCase("CFAgaricMushroom", CFShopCategory.Ingredient)]
    [TestCase("CFAirLily", CFShopCategory.Ingredient)]
    [TestCase("CFBloodFlower", CFShopCategory.Ingredient)]
    [TestCase("CFSilverNeedle", CFShopCategory.Ingredient)]
    [TestCase("CFChromiumSlime", CFShopCategory.Ingredient)]
    [TestCase("CFSeedWheat", CFShopCategory.Farming)]
    [TestCase("CFSeedSage", CFShopCategory.Farming)]
    [TestCase("CFFork", CFShopCategory.Farming)]
    [TestCase("CFCheapFur", CFShopCategory.Material)]
    [TestCase("CFFur", CFShopCategory.Material)]
    [TestCase("CFGoodFur", CFShopCategory.Material)]
    [TestCase("CFWoodLog", CFShopCategory.Material)]
    [TestCase("CFBirchWoodLog", CFShopCategory.Material)]
    [TestCase("CFLucensWoodLog", CFShopCategory.Material)]
    [TestCase("CFSpruceWoodLog", CFShopCategory.Material)]
    [TestCase("CFIronBuckle", CFShopCategory.Material)]
    [TestCase("CFString", CFShopCategory.Material)]
    [TestCase("CFBucket", CFShopCategory.Container)]
    [TestCase("CFBowlWooden", CFShopCategory.Container)]
    [TestCase("CFPlateWooden", CFShopCategory.Container)]
    [TestCase("CFPlatePie", CFShopCategory.Container)]
    [TestCase("CFWoodenBeerMug", CFShopCategory.Container)]
    [TestCase("CFMetalBeerMug", CFShopCategory.Container)]
    [TestCase("CFSteelBeerMug", CFShopCategory.Container)]
    [TestCase("CFSteelWoodBeerMug", CFShopCategory.Container)]
    [TestCase("CFCanteenWater", CFShopCategory.Container)]
    [TestCase("CFPetSaddlebagsItem", CFShopCategory.Container)]
    [TestCase("CFFluteInstrument", CFShopCategory.Fun)]
    [TestCase("CFLyraInstrument", CFShopCategory.Fun)]
    [TestCase("CFd6Dice", CFShopCategory.Fun)]
    [TestCase("CFd20Dice", CFShopCategory.Fun)]
    [TestCase("CFTorch", CFShopCategory.Equipment)]
    [TestCase("CFRope", CFShopCategory.Equipment)]
    [TestCase("CFPaper", CFShopCategory.Equipment)]
    [TestCase("CFPetCollarItem", CFShopCategory.Equipment)]
    [TestCase("CFPetHarnessItem", CFShopCategory.Equipment)]
    [TestCase("CFLightBarding", CFShopCategory.Equipment)]
    [TestCase("CFHeavyBarding", CFShopCategory.Equipment)]
    [TestCase("CFGuidebookCooking", CFShopCategory.Book)]
    [TestCase("CFFoodBread", CFShopCategory.Food)]
    public async Task TheShopFilesItUnderItsFilterAtAPrice(string id, CFShopCategory expected)
    {
        CFShopListing listing = default!;
        await Client.WaitPost(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(id);
            listing = CFShopView.ToListing(proto, factory: Client.ResolveDependency<IComponentFactory>());
        });

        Assert.Multiple(() =>
        {
            Assert.That(listing.Category, Is.EqualTo(expected));
            // The Buy button is disabled at 0, and the server refuses an unpriced item.
            Assert.That(listing.CostCopper, Is.GreaterThan(0));
        });
    }

    // Pathfinder's prices where it has the item: Player Core's torch, mug, rope and saddlebags, and barding.
    [TestCase("CFTorch", 1)]
    [TestCase("CFWoodenBeerMug", 1)]
    [TestCase("CFRope", 50)]
    [TestCase("CFPetSaddlebagsItem", 20)]
    [TestCase("CFLightBarding", 1000)]
    [TestCase("CFHeavyBarding", 2500)]
    [TestCase("CFPlateIron", 50)]
    [TestCase("CFPlateGold", 2500)]
    [TestCase("CFBowlCopper", 25)]
    [TestCase("CFBowlIron", 50)]
    [TestCase("CFBowlGold", 2500)]
    [TestCase("CFSteelGobletCopper", 25)]
    [TestCase("CFSteelGobletIron", 50)]
    [TestCase("CFSteelGobletGold", 2500)]
    [TestCase("CFLuteInstrument", 80)]
    [TestCase("CFVirtuosoLute", 5000)]
    public async Task APricedItemCostsWhatItShould(string id, int copper)
    {
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(id);
            var listing = CFShopView.ToListing(proto, factory: Client.ResolveDependency<IComponentFactory>());
            Assert.That(listing.CostCopper, Is.EqualTo(copper));
        });
    }

    // A pet's body can be held, but it is not for sale.
    [TestCase("CFCompanionMoth", false)]
    [TestCase("CFFamiliarBodyRat", false)]
    [TestCase("CFRapier", true)]
    public async Task TheShopStocksItemsAndNoCreatures(string id, bool stocked)
    {
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ProtoMan.Index<EntityPrototype>(id);
            Assert.That(CFShopView.Stocks(proto, Client.ResolveDependency<IComponentFactory>()), Is.EqualTo(stocked));
        });
    }
}
