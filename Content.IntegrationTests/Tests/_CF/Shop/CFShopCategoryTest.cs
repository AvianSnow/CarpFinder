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
}
