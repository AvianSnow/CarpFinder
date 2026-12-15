using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Crafting;
using Content.IntegrationTests.Fixtures;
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
                    sizes.Add(Descendants<Button>(window.RecipeList).Select(b => b.Size).ToList()));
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
}
