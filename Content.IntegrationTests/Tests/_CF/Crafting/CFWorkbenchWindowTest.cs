using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Crafting;
using Content.Client.CF.Crafting.Stations;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.UserInterface;
using Robust.Shared.Maths;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Modular;
using Robust.Shared.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Crafting;

/// <summary>The workbench window's layout: the recipe list stays put whatever is selected.</summary>
[TestFixture]
[TestOf(typeof(CFWorkbenchWindow))]
public sealed class CFWorkbenchWindowTest : GameTest
{
    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T match)
                yield return match;
            foreach (var inner in Descendants<T>(child))
                yield return inner;
        }
    }

    [Test]
    public async Task DailyProjectShowsTheDiscountAndLeavesCraftDisabledWhenOneBarShort()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFWorkbenchWindow();
            window.UpdateState(new CFWorkbenchState(new List<CFWorkbenchEntry>
            {
                new("RatArmor", 14, false, null, new List<bool> { false }, HasProjectMaterials: true),
                new("IronBuckle", 14, true, null, new List<bool> { true }),
            }, new List<CFWorkbenchModularEntry>(), new List<NetEntity>()));
            window.Pick("RatArmor");
            var project = Descendants<Button>(window).Single(b => b.Name == "ProjectButton");
            var craft = Descendants<Button>(window).Single(b => b.Name == "CraftButton");
            Assert.That(project.Visible);
            Assert.That(project.Disabled, Is.False);
            Assert.That(project.ToolTip, Does.Contain("x5").And.Contain("x6"));
            Assert.That(craft.Disabled);
            window.Pick("IronBuckle");
            Assert.That(project.Visible, Is.False);
            Assert.That(craft.Disabled, Is.False);
        });
    }

    [Test]
    public async Task RecipeButtonsKeepTheirSizeWhenSelected()
    {
        CFWorkbenchWindow window = null!;
        ProtoId<CFCraftingRecipePrototype> shortest = default, longest = default;

        await Client.WaitPost(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var recipes = prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>()
                .OrderBy(r => prototypes.Index(r.Result).Description.Length)
                .ToList();
            shortest = recipes[0].ID;
            longest = recipes[^1].ID;

            window = new CFWorkbenchWindow();
            window.OpenCentered();
            window.SetSize = new Vector2(720, 480);
            window.UpdateState(new CFWorkbenchState(
                recipes.Select(r => new CFWorkbenchEntry(r.ID, 14, true, null, r.Requirements.Select(_ => true).ToList())).ToList(),
                new List<CFWorkbenchModularEntry>(), new List<NetEntity>()));
        });

        try
        {
            var sizes = new List<List<Vector2>>();
            foreach (var pick in new[] { shortest, longest, shortest })
            {
                await Client.WaitPost(() => window.Pick(pick));
                await Pair.RunTicksSync(3);
                await Client.WaitPost(() =>
                    sizes.Add(Descendants<ContainerButton>(window.RecipeList).Select(b => b.Size).ToList()));
            }

            Assert.That(sizes[0], Is.Not.Empty);
            Assert.That(sizes[1], Is.EqualTo(sizes[0]), "Picking the longest description moved the list.");
            Assert.That(sizes[2], Is.EqualTo(sizes[0]));
            Assert.That(sizes[0].Select(s => s.Y).Distinct().Count(), Is.EqualTo(1), "Every recipe button is as tall as the others.");
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }
    }

    [Test]
    public async Task CustomizeOffersEveryPieceOfEachSlot()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFWorkbenchWindow();
            window.UpdateState(new CFWorkbenchState(new List<CFWorkbenchEntry>(), new List<CFWorkbenchModularEntry>
            {
                new(NetEntity.Invalid, "LeatherArmor",
                    new List<ProtoId<CFModularSlotPrototype>> { "Arms", "Chest", "Legs" },
                    new Dictionary<ProtoId<CFModularSlotPrototype>, ProtoId<CFModularPartPrototype>> { ["Legs"] = "CFLeatherSkirt" }),
            }, new List<NetEntity>()));

            var dropdowns = Descendants<OptionButton>(window.SlotGrid).ToList();
            Assert.That(dropdowns, Has.Count.EqualTo(3), "One dropdown per slot.");
            Assert.That(dropdowns[0].ItemCount, Is.EqualTo(3), "Arms: none, bracers and sleeves.");
            Assert.That(dropdowns[1].ItemCount, Is.EqualTo(2), "Chest: none and straps.");
            Assert.That(dropdowns[2].SelectedId, Is.Not.EqualTo(0), "The skirt already on shows as chosen.");

            window.Close();
        });
    }

    [Test]
    public async Task EachBenchGetsItsStation()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(CFCraftStations.For(new[] { "CFRecipeAnvil" }), Is.TypeOf<CFAnvilStationView>());
            Assert.That(CFCraftStations.For(new[] { "CFRecipeSewing" }), Is.TypeOf<CFTailorStationView>());
            Assert.That(CFCraftStations.For(new[] { "CFRecipeWorkbench" }), Is.TypeOf<CFPlainStationView>());
        });
    }

    [Test]
    public async Task ASlotIsDimmedWhenItsMaterialIsMissing()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var recipe = prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>()
                .First(r => r.Requirements.Count >= 2 && r.Tag == "CFRecipeAnvil");
            var met = recipe.Requirements.Select((_, i) => i == 0).ToList();

            var view = CFCraftStations.For(new[] { "CFRecipeAnvil" });
            view.Show(null, recipe, met);

            Assert.That(view.Slots, Has.Count.EqualTo(recipe.Requirements.Count), "One slot per material, overflow included.");
            Assert.That(view.Slots[0].Missing, Is.False);
            Assert.That(view.Slots[1].Missing, Is.True);

            view.Show(null, null, new List<bool>());
            Assert.That(view.Slots, Is.Empty, "Nothing selected, nothing to show.");
        });
    }

    [Test]
    public async Task TheWindowFitsASmallScreen()
    {
        CFWorkbenchWindow window = null!;
        var outside = new List<string>();
        var recipes = new List<ProtoId<CFCraftingRecipePrototype>>();

        await Client.WaitPost(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var anvil = prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>()
                .Where(r => r.Tag == "CFRecipeAnvil")
                .OrderByDescending(r => r.Requirements.Count)
                .ThenByDescending(r => prototypes.Index(r.Result).Description.Length)
                .ToList();
            recipes.AddRange(anvil.Take(3).Select(r => (ProtoId<CFCraftingRecipePrototype>) r.ID));

            window = new CFWorkbenchWindow();
            window.SetStation(null, new[] { "CFRecipeAnvil" });
            window.OpenCentered();
            window.SetSize = new Vector2(760, 520);
            LayoutContainer.SetPosition(window, Vector2.Zero);
            window.UpdateState(new CFWorkbenchState(
                anvil.Select(r => new CFWorkbenchEntry(r.ID, 14, false, null, r.Requirements.Select(_ => false).ToList())).ToList(),
                new List<CFWorkbenchModularEntry>(), new List<NetEntity>()));
        });

        try
        {
            foreach (var recipe in recipes)
            {
                await Client.WaitPost(() => window.Pick(recipe));
                await Pair.RunTicksSync(3);
                await Client.WaitPost(() =>
                    CFSmallScreenTest.FindOutside(window, UIBox2.FromDimensions(window.GlobalPosition, window.Size), recipe.Id, outside));
            }

            Assert.That(outside, Is.Empty, string.Join("\n", outside));
            await Client.WaitPost(() => Assert.That(window.Station, Is.TypeOf<CFAnvilStationView>()));
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }
    }

    [Test]
    public async Task TheBarShowsWhatLiesOnTheBench()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFWorkbenchWindow();
            var item = Client.EntMan.Spawn("CFIronBar1");
            window.UpdateState(new CFWorkbenchState(new List<CFWorkbenchEntry>(), new List<CFWorkbenchModularEntry>(),
                new List<NetEntity> { Client.EntMan.GetNetEntity(item), NetEntity.Invalid }));
            Assert.That(window.BenchBar.ChildCount, Is.EqualTo(1), "One item on the bench; one the client has not got is skipped.");
            window.Close();
        });
    }
}
