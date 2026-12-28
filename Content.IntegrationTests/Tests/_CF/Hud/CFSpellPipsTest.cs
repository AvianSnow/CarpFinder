using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Character;
using Content.Client.CF.Hud;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests.CF.Hud;

/// <summary>A prepared caster's slots left, shown under the HUD's Custom section.</summary>
[TestFixture]
[TestOf(typeof(CFSpellPips))]
public sealed class CFSpellPipsTest : GameTest
{
    private static CFSpellbookComponent Prepared()
    {
        var book = new CFSpellbookComponent();
        var entry = CFCastingEntries.EnsureMain(book);
        entry.Prepared = true;
        entry.Slots = new List<int> { 0, 3, 2 };
        // Shorter than the slots: rank 2 has spent nothing yet.
        entry.Expended = new List<int> { 0, 1 };
        Prepare(entry, 1, spent: 1, ready: 2);
        Prepare(entry, 2, spent: 0, ready: 2);
        return book;
    }

    private static void Prepare(CFCastingEntry entry, int rank, int spent, int ready)
    {
        for (var i = 0; i < spent + ready; i++)
        {
            var slot = new CFPreparedSlot("Bless", rank);
            slot.Spent = i < spent;
            entry.PreparedSlots.Add(slot);
        }
    }

    private static List<string?> Texts(CFSpellbookComponent book)
    {
        var pips = new CFSpellPips();
        pips.SetBook(book, null, prepared: true);
        return Descendants(pips).OfType<Label>().Select(label => label.Text).ToList();
    }

    // A patron's spell is prepared beyond the slots, and an unfilled slot holds nothing to cast.
    [TestCase(2, 2, 1, "1/3")]
    [TestCase(2, 1, 0, "0/2")]
    public async Task APreparedRowCountsWhatIsPreparedNotWhatIsSpent(int slots, int spent, int ready, string expected)
    {
        await Client.WaitAssertion(() =>
        {
            var book = new CFSpellbookComponent();
            var entry = CFCastingEntries.EnsureMain(book);
            entry.Prepared = true;
            entry.Slots = new List<int> { 0, slots };
            entry.Expended = new List<int> { 0, spent };
            Prepare(entry, 1, spent, ready);

            Assert.That(Texts(book), Does.Contain(expected));
        });
    }

    // The character sheet's rank headings count the same way as the HUD.
    [TestCase(2, 2, 1, 1, 3)]
    [TestCase(2, 1, 0, 0, 2)]
    public async Task TheSheetCountsAPreparedRankAsTheHudDoes(int slots, int spent, int ready, int left, int total)
    {
        await Client.WaitAssertion(() =>
        {
            var book = new CFSpellbookComponent();
            var entry = CFCastingEntries.EnsureMain(book);
            entry.Prepared = true;
            entry.Slots = new List<int> { 0, slots };
            entry.Expended = new List<int> { 0, spent };
            Prepare(entry, 1, spent, ready);

            var expected = Robust.Shared.Localization.Loc.GetString("cf-sheet-spells-slots", ("remaining", left), ("max", total));
            Assert.That(CFSpellsTab.SlotsText(entry, 1, 0), Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task DivineFontsSpareSlotsCount()
    {
        await Client.WaitAssertion(() =>
        {
            var book = new CFSpellbookComponent();
            var entry = CFCastingEntries.EnsureMain(book);
            entry.Prepared = true;
            entry.Slots = new List<int> { 0, 5 };
            entry.SpareSlotSpells.Add("Heal");
            Prepare(entry, 1, spent: 0, ready: 1);

            Assert.That(Texts(book), Does.Contain("5/5"));
        });
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    [Test]
    public async Task PreparedSlotsShowWhenAsked()
    {
        await Client.WaitAssertion(() =>
        {
            var pips = new CFSpellPips();
            pips.SetBook(Prepared(), null, prepared: true);

            Assert.That(pips.Visible);
            var texts = Descendants(pips).OfType<Label>().Select(label => label.Text).ToList();
            Assert.That(texts, Does.Contain("2/3").And.Contain("2/2"));
        });
    }

    [Test]
    public async Task PreparedSlotsHiddenOtherwise()
    {
        await Client.WaitAssertion(() =>
        {
            var pips = new CFSpellPips();
            pips.SetBook(Prepared(), null);

            Assert.That(pips.Visible, Is.False);
        });
    }
}
