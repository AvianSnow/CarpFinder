using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Client.CF.Character;
using Content.Client.CF.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Items;
using Content.Shared.CF.Templates;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Guidebook;

/// <summary>
/// The guidebook's lists are built from the prototypes. Each list must give every option a card, and every card's
/// text must be real text, not a locale key.
/// </summary>
[TestFixture]
public sealed class CFGuideEmbedTest : GameTest
{
    [Test]
    public async Task OptionTextDescribesAFighter()
    {
        await Client.WaitAssertion(() =>
        {
            var fighter = CProtoMan.Index(new ProtoId<CFClassPrototype>("Fighter"));
            var text = CFOptionText.DescribeClass(fighter);

            Assert.That(text, Does.StartWith(Loc.GetString(fighter.Description)));
            Assert.That(text, Does.Contain("Level 1: "));
            Assert.That(CFOptionText.Stat("cf-character-builder-stat-hp", "10"), Is.EqualTo("HIT POINTS: 10"));
            Assert.That(CFOptionText.Feet(25), Does.StartWith("25 "));
        });
    }

    private static readonly Regex RawKey = new("^cf-[a-z0-9-]+$");

    private static Dictionary<string, string> Args(params (string Key, string Value)[] args)
    {
        var dict = new Dictionary<string, string>();
        foreach (var (key, value) in args)
            dict[key] = value;
        return dict;
    }

    private static T Parsed<T>(T tag, Dictionary<string, string> args) where T : IDocumentTag
    {
        Assert.That(tag.TryParseTag(args, out _), $"{typeof(T).Name} refused {string.Join(", ", args)}");
        return tag;
    }

    private static void AssertResolved(IEnumerable<CFGuideCard> cards)
    {
        foreach (var card in cards)
        {
            Assert.That(RawKey.IsMatch(card.Title), Is.False, $"raw key as a title: {card.Title}");
            foreach (var line in card.Lines)
                Assert.That(RawKey.IsMatch(line), Is.False, $"{card.Title}: raw key {line}");
        }
    }

    [Test]
    public async Task EveryAncestryGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            var all = CProtoMan.EnumeratePrototypes<CFAncestryPrototype>().ToList();
            Assert.That(Parsed(new CFGuideAncestryList(), Args()).Cards, Has.Count.EqualTo(all.Count));
            Assert.That(Parsed(new CFGuideAncestryList(), Args(("Rarity", "Rare"))).Cards,
                Has.Count.EqualTo(all.Count(a => a.Rarity == CFRarity.Rare)));
        });
    }

    [Test]
    public async Task EveryHeritageGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            var all = CProtoMan.EnumeratePrototypes<CFHeritagePrototype>().ToList();
            Assert.That(Parsed(new CFGuideHeritageList(), Args()).Cards, Has.Count.EqualTo(all.Count));
            Assert.That(Parsed(new CFGuideHeritageList(), Args(("Ancestry", "Dwarf"))).Cards,
                Has.Count.EqualTo(all.Count(h => h.Ancestries.Contains("Dwarf"))));
            Assert.That(Parsed(new CFGuideHeritageList(), Args(("Ancestry", "Versatile"))).Cards,
                Has.Count.EqualTo(all.Count(h => h.Ancestries.Count == 0)));
        });
    }

    [Test]
    public async Task AnUnknownArgumentFailsTheTag()
    {
        // The tags log an error for a bad argument, as they should; these two are expected.
        bool Expected(string sawmill, Serilog.Events.LogEvent _) => sawmill == "guidebook.cf";
        Pair.ClientLogHandler.JudgeLog += Expected;
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(new CFGuideAncestryList().TryParseTag(Args(("Rarity", "Mythic")), out _), Is.False);
                Assert.That(new CFGuideHeritageList().TryParseTag(Args(("Ancestry", "NoSuchAncestry")), out _), Is.False);
            });
        }
        finally
        {
            Pair.ClientLogHandler.JudgeLog -= Expected;
        }
    }

    [Test]
    public async Task EveryCardTextResolves()
    {
        await Client.WaitAssertion(() =>
        {
            AssertResolved(Parsed(new CFGuideAncestryList(), Args()).Cards);
            AssertResolved(Parsed(new CFGuideHeritageList(), Args()).Cards);
            AssertResolved(Parsed(new CFGuideBackgroundList(), Args()).Cards);
            AssertResolved(Parsed(new CFGuideClassList(), Args(("Book", "Core"))).Cards);
            AssertResolved(Parsed(new CFGuideClassList(), Args(("Book", "Expanded"))).Cards);
            AssertResolved(Parsed(new CFGuideDeityList(), Args()).Cards);
            AssertResolved(Parsed(new CFGuideTemplateList(), Args()).Cards);
        });
    }

    [Test]
    public async Task ACardWithoutASpriteStillBuilds()
    {
        await Client.WaitAssertion(() =>
        {
            var card = new CFGuideCard("x", null, new List<string>(), "y");
            Assert.That(card.Lines, Is.EqualTo(new[] { "y" }));
        });
    }

    [Test]
    public async Task EveryBackgroundGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Parsed(new CFGuideBackgroundList(), Args()).Cards,
                Has.Count.EqualTo(CProtoMan.EnumeratePrototypes<CFBackgroundPrototype>().Count()));
        });
    }

    [Test]
    public async Task EveryClassIsInOneBook()
    {
        await Client.WaitAssertion(() =>
        {
            var core = Parsed(new CFGuideClassList(), Args(("Book", "Core"))).Cards.Select(c => c.Title).ToList();
            var expanded = Parsed(new CFGuideClassList(), Args(("Book", "Expanded"))).Cards.Select(c => c.Title).ToList();
            var fighter = Loc.GetString(CProtoMan.Index(new ProtoId<CFClassPrototype>("Fighter")).Name);
            var alchemist = Loc.GetString(CProtoMan.Index(new ProtoId<CFClassPrototype>("Alchemist")).Name);

            Assert.That(core.Count + expanded.Count, Is.EqualTo(CProtoMan.EnumeratePrototypes<CFClassPrototype>().Count()));
            Assert.That(core, Does.Contain(fighter));
            Assert.That(expanded, Does.Contain(alchemist));
        });
    }

    [Test]
    public async Task EveryDeityGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Parsed(new CFGuideDeityList(), Args()).Cards,
                Has.Count.EqualTo(CProtoMan.EnumeratePrototypes<CFDeityPrototype>().Count()));
        });
    }

    [Test]
    public async Task EveryTemplateGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Parsed(new CFGuideTemplateList(), Args()).Cards,
                Has.Count.EqualTo(CProtoMan.EnumeratePrototypes<CFMonsterTemplatePrototype>().Count(t => !t.ID.Contains("Test"))));
        });
    }

    /// <summary>The guidebook's search calls <c>SetHiddenState(true, query)</c> on every card it finds.</summary>
    [Test]
    public async Task SearchFiltersBackgrounds()
    {
        await Client.WaitAssertion(() =>
        {
            var cards = Parsed(new CFGuideBackgroundList(), Args()).Cards;
            foreach (var card in cards)
                card.SetHiddenState(true, "acolyte");

            var visible = cards.Where(c => c.Visible).ToList();
            Assert.That(visible, Is.Not.Empty);
            Assert.That(visible.Count, Is.LessThan(cards.Count));
            Assert.That(visible.All(c => c.CheckMatchesSearch("acolyte")));
        });
    }

    private bool IsRitual(CFSpellPrototype spell) => spell.Traits.Any(t => t.Id == "Ritual");

    [Test]
    public async Task RankListsMatchTheCatalog()
    {
        await Client.WaitAssertion(() =>
        {
            var spells = CProtoMan.EnumeratePrototypes<CFSpellPrototype>().ToList();
            for (var rank = 0; rank <= CFGuideSpellList.MaxRank; rank++)
            {
                var expected = spells.Count(s => s.Rank == rank && s.Traditions.Count > 0 && !IsRitual(s));
                var cards = Parsed(new CFGuideSpellList(), Args(("Rank", rank.ToString()))).Cards;
                Assert.That(cards, Has.Count.EqualTo(expected), $"rank {rank}");
                AssertResolved(cards);
            }
        });
    }

    [Test]
    public async Task FocusListHoldsOnlyFocusSpells()
    {
        await Client.WaitAssertion(() =>
        {
            var expected = CProtoMan.EnumeratePrototypes<CFSpellPrototype>()
                .Count(s => s.Traditions.Count == 0 && !IsRitual(s));
            Assert.That(Parsed(new CFGuideSpellList(), Args(("Focus", "true"))).Cards, Has.Count.EqualTo(expected));
        });
    }

    [Test]
    public async Task NoRitualIsListed()
    {
        await Client.WaitAssertion(() =>
        {
            var resurrect = CProtoMan.Index(new ProtoId<CFSpellPrototype>("Resurrect")).Name;
            var titles = Parsed(new CFGuideSpellList(), Args(("Focus", "true"))).Cards.Select(c => c.Title)
                .Concat(Enumerable.Range(0, CFGuideSpellList.MaxRank + 1)
                    .SelectMany(r => Parsed(new CFGuideSpellList(), Args(("Rank", r.ToString()))).Cards)
                    .Select(c => c.Title));
            Assert.That(titles, Does.Not.Contain(resurrect));
        });
    }

    [Test]
    public async Task BothRankAndFocusFailsTheTag()
    {
        bool Expected(string sawmill, Serilog.Events.LogEvent _) => sawmill == "guidebook.cf";
        Pair.ClientLogHandler.JudgeLog += Expected;
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(new CFGuideSpellList().TryParseTag(Args(("Rank", "1"), ("Focus", "true")), out _), Is.False);
                Assert.That(new CFGuideSpellList().TryParseTag(Args(), out _), Is.False);
                Assert.That(new CFGuideSpellList().TryParseTag(Args(("Rank", "9")), out _), Is.False);
            });
        }
        finally
        {
            Pair.ClientLogHandler.JudgeLog -= Expected;
        }
    }

    [Test]
    public async Task EveryCategoryListsItsRecipes()
    {
        await Client.WaitAssertion(() =>
        {
            var recipes = CProtoMan.EnumeratePrototypes<CFCraftingRecipePrototype>().ToList();
            foreach (var category in System.Enum.GetValues<CFRecipeCategory>())
            {
                var cards = Parsed(new CFGuideRecipeList(), Args(("Category", category.ToString()))).Cards;
                Assert.That(cards, Has.Count.EqualTo(recipes.Count(r => r.Category == category)), category.ToString());
                AssertResolved(cards);
            }
        });
    }

    [Test]
    public async Task AlchemyNamesTheCauldronAndTheFeat()
    {
        await Client.WaitAssertion(() =>
        {
            var recipe = CProtoMan.Index(new ProtoId<CFCraftingRecipePrototype>("ElixirOfLifeMinor"));
            var title = CProtoMan.Index<EntityPrototype>(recipe.Result).Name;
            var cauldron = CProtoMan.Index(new EntProtoId("CFCauldron")).Name;
            var card = Parsed(new CFGuideRecipeList(), Args(("Category", "Alchemy"))).Cards.Single(c => c.Title == title);

            Assert.That(card.Lines.Any(l => l.Contains(cauldron)), $"no station line naming {cauldron}");
            Assert.That(card.Lines.Any(l => l.Contains("Alchemical Crafting") || l.Contains("Magical Crafting")), "no feat line");
            Assert.That(card.Lines.Any(l => l.Contains("formula")), "no formula line");
        });
    }

    [Test]
    public async Task ARecipeWhoseResultHasNoItemLevelHasNoDc()
    {
        await Client.WaitAssertion(() =>
        {
            var factory = Client.ResolveDependency<IComponentFactory>();
            var recipe = CProtoMan.EnumeratePrototypes<CFCraftingRecipePrototype>()
                .FirstOrDefault(r => !CProtoMan.Index<EntityPrototype>(r.Result).TryComp<CFItemComponent>(out _, factory));
            if (recipe == null)
                Assert.Ignore("Every recipe result has an item level.");

            var title = CProtoMan.Index<EntityPrototype>(recipe!.Result).Name;
            var card = Parsed(new CFGuideRecipeList(), Args(("Category", recipe.Category.ToString()))).Cards
                .First(c => c.Title.StartsWith(title));
            Assert.That(card.Lines.Any(l => l.StartsWith("Item level")), Is.False);
        });
    }

    [Test]
    public async Task EveryCookingRecipeGetsACard()
    {
        await Client.WaitAssertion(() =>
        {
            var total = 0;
            foreach (var type in System.Enum.GetValues<CFFoodType>())
            {
                var cards = Parsed(new CFGuideCookingList(), Args(("FoodType", type.ToString()))).Cards;
                AssertResolved(cards);
                total += cards.Count;
            }

            Assert.That(total, Is.EqualTo(CProtoMan.EnumeratePrototypes<CFCookingRecipePrototype>().Count()));
        });
    }

    [Test]
    public async Task EveryCookingTagHasAName()
    {
        var loc = Client.ResolveDependency<ILocalizationManager>();
        await Client.WaitAssertion(() =>
        {
            foreach (var recipe in CProtoMan.EnumeratePrototypes<CFCookingRecipePrototype>())
            {
                foreach (var requirement in recipe.Requirements)
                {
                    var tags = requirement switch
                    {
                        CFTagRequired r => r.Tags.Select(t => t.Id),
                        CFTagBlocked b => b.Tags.Select(t => t.Id),
                        _ => Enumerable.Empty<string>(),
                    };
                    foreach (var tag in tags)
                        Assert.That(loc.HasString($"cf-guide-tag-{tag.ToLowerInvariant()}"), $"{recipe.ID}: no name for {tag}");
                }
            }
        });
    }

    /// <summary>The user's request: an ancestry is shown on a body that fits it, not the default human one.</summary>
    [Test]
    public async Task AnAncestryCardUsesTheAncestrysOwnBody()
    {
        await Client.WaitAssertion(() =>
        {
            var cards = Parsed(new CFGuideAncestryList(), Args()).Cards;
            string DollOf(string species) => CProtoMan.Index<SpeciesPrototype>(species).DollPrototype.Id;
            CFGuideCard Card(string ancestry) =>
                cards.Single(c => c.Title == Loc.GetString(CProtoMan.Index<CFAncestryPrototype>(ancestry).Name));

            Assert.That(Card("Kobold").Figure, Is.EqualTo(DollOf("CF-Kobold-Animal")));
            Assert.That(Card("Lizardfolk").Figure, Is.EqualTo(DollOf("CF-Lizardfolk-Reptilian")));
            Assert.That(Card("Gnome").Figure, Is.EqualTo(DollOf("CF-Gnome")));
        });
    }

    /// <summary>
    /// The user's request: the figures wear the common clothes every character starts in. Only the clothes: a backpack
    /// full of kit would be dozens of unseen entities per card.
    /// </summary>
    [Test]
    public async Task EveryAncestryFigureIsDressed()
    {
        var ui = Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var inventory = CEntMan.System<InventorySystem>();
            var list = Parsed(new CFGuideAncestryList(), Args());
            ui.RootControl.AddChild(list);
            foreach (var card in list.Cards)
            {
                Assert.That(card.FigureEntity, Is.Not.Null, $"{card.Title} has no figure");
                var figure = card.FigureEntity!.Value;
                var dressed = inventory.TryGetSlotEntity(figure, "jumpsuit", out _)
                              || inventory.TryGetSlotEntity(figure, "shoes", out _);
                Assert.That(dressed, $"{card.Title}'s figure wears nothing");
                Assert.That(inventory.TryGetSlotEntity(figure, "back", out _), Is.False, $"{card.Title}'s figure carries a pack");
            }

            ui.RootControl.RemoveChild(list);
        });
    }

    /// <summary>A figure is a client entity: it exists only while its card is on screen.</summary>
    [Test]
    public async Task AFigureLivesOnlyWhileItsCardIsShown()
    {
        var ui = Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>();
        var shown = new List<EntityUid>();
        await Client.WaitAssertion(() =>
        {
            var list = Parsed(new CFGuideAncestryList(), Args());
            Assert.That(list.Cards.All(c => c.FigureEntity == null), "a card spawned its figure before it was shown");

            ui.RootControl.AddChild(list);
            shown.AddRange(list.Cards.Select(c => c.FigureEntity!.Value));
            ui.RootControl.RemoveChild(list);
            Assert.That(list.Cards.All(c => c.FigureEntity == null));
        });

        await Client.WaitRunTicks(2);
        await Client.WaitAssertion(() =>
        {
            foreach (var figure in shown)
                Assert.That(CEntMan.Deleted(figure), "a figure outlived its card");
        });
    }
}
