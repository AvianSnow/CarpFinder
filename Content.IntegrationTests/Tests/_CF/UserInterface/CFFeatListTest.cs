using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>The feat lists fold by level, and can be searched and sorted.</summary>
[TestFixture]
[TestOf(typeof(Pf2eSelectionView))]
public sealed class CFFeatListTest : GameTest
{
    private static List<Pf2eListEntry> Feats(bool levels = true) => new()
    {
        new() { Id = "b", Name = "Bee", Level = levels ? 1 : null },
        new() { Id = "a", Name = "Ant", Level = levels ? 1 : null },
        new() { Id = "c", Name = "Cow", Level = levels ? 2 : null },
    };

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static List<Collapsible> Folds(Control view) => Descendants(view).OfType<Collapsible>().ToList();

    private static List<string> Headings(Control view) =>
        Folds(view).Select(fold => Descendants(fold).OfType<CollapsibleHeading>().Single().Title!).ToList();

    private static List<string> Names(Control root) => Descendants(root)
        .OfType<Button>()
        .Where(button => button is { ToggleMode: true, Text: "Ant" or "Bee" or "Cow" })
        .Select(button => button.Text!)
        .ToList();

    [Test]
    public async Task FeatsFoldByLevelAndSort()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new Pf2eSelectionView();
            view.Show("Feats", "All", Feats(), null);

            Assert.That(Headings(view), Is.EqualTo(new[] { "Level 1 (2)", "Level 2 (1)" }));
            Assert.That(Folds(view).All(fold => fold.BodyVisible));
            Assert.That(Names(view), Is.EqualTo(new[] { "Ant", "Bee", "Cow" }));

            view.ToggleLevelOrder();
            Assert.That(Headings(view), Is.EqualTo(new[] { "Level 2 (1)", "Level 1 (2)" }));

            view.ToggleNameOrder();
            Assert.That(Names(Folds(view)[1]), Is.EqualTo(new[] { "Bee", "Ant" }));
        });
    }

    [Test]
    public async Task SearchKeepsThePick()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new Pf2eSelectionView();
            view.Show("Feats", "All", Feats(), "c");
            view.SetSearch("an");

            Assert.That(Headings(view), Is.EqualTo(new[] { "Level 1 (1)" }));
            var accept = Descendants(view).OfType<Button>().Single(button => button.Name == "AcceptButton");
            Assert.That(accept.Disabled, Is.False);
        });
    }

    [Test]
    public async Task NoMatchShowsNoFolds()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new Pf2eSelectionView();
            view.Show("Feats", "All", Feats(), null);
            view.SetSearch("zzz");

            Assert.That(Folds(view), Is.Empty);
            var empty = Robust.Shared.Localization.Loc.GetString("cf-character-builder-filter-empty");
            Assert.That(Descendants(view).OfType<Label>().Any(label => label.Text == empty));
        });
    }

    [Test]
    public async Task ClosedLevelStaysClosed()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new Pf2eSelectionView();
            view.Show("Feats", "All", Feats(), null);
            view.SetLevelOpen(1, false);
            view.SetSearch("");

            Assert.That(Folds(view)[0].BodyVisible, Is.False);
            Assert.That(Folds(view)[1].BodyVisible);
        });
    }

    [Test]
    public async Task ListsWithoutLevelsAreFlat()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new Pf2eSelectionView();
            view.Show("Ancestry", "All", Feats(levels: false), null);

            Assert.That(Folds(view), Is.Empty);
            Assert.That(Names(view).Count, Is.EqualTo(3));
        });
    }
}
