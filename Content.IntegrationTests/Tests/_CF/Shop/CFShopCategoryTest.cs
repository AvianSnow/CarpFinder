using Content.Client.CF.Character;
using Content.Client.CF.Shop;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Shop;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Shop;

/// <summary>Which of the merchant shop's filters lists an item, and that what players ask for can be bought.</summary>
[TestFixture]
[TestOf(typeof(CFShopView))]
public sealed class CFShopCategoryTest : GameTest
{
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
