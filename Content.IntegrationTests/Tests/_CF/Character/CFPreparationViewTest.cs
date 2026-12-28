using Content.Client.UserInterface.Systems.Character.Windows;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface;
﻿using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Character;
using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Classes;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFPreparationView))]
public sealed class CFPreparationViewTest : GameTest
{
    [Test]
    public async Task CompactSheetKeepsEverySkillInTwoColumns()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CharacterWindow();
            var hero = CEntMan.Spawn(null);
            var combat = CEntMan.AddComponent<Content.Shared.CF.Combat.CFCombatantComponent>(hero);
            combat.ClassId = "Wizard";
            combat.ProficiencyRanks["Arcana"] = CFProficiencyRank.Expert;
            combat.ProficiencyRanks["Athletics"] = CFProficiencyRank.Trained;
            window.SheetTab.Update(hero);
            window.ReactionsTab.Update(hero);
            window.SpellsTab.Update(hero);
            window.OpenCentered();
            var columns = Descendants(window.SheetTab).OfType<BoxContainer>()
                .Where(c => c.Children.OfType<CFSheetSkillRow>().Any()).ToList();
            Assert.That(columns.Count, Is.EqualTo(2));
            var skills = columns.SelectMany(c => c.Children.OfType<CFSheetSkillRow>()).Select(r => r.SkillId);
            Assert.That(skills, Is.EquivalentTo(CFSkills.Column1.Concat(CFSkills.Column2).Concat(CFSkills.Column3)));
            var sections = Descendants(window.SheetTab).OfType<Collapsible>().ToArray();
            Assert.That(sections.Length, Is.EqualTo(4));
            Assert.That(sections.All(section => section.BodyVisible));
            foreach (var section in sections)
            {
                section.BodyVisible = false;
                window.SheetTab.Update(hero);
                Assert.That(section.Body!.Visible, Is.False);
                Assert.That(sections.Count(other => other.BodyVisible), Is.EqualTo(3));
                Assert.That(Descendants(window.SheetTab).Single(c => c.Name == "XpBar").Visible);
                section.BodyVisible = true;
            }
            window.SheetTab.ShowSkills(true);
            var trained = Descendants(window.SheetTab).OfType<CFSheetSkillRow>().ToArray();
            Assert.That(trained.All(row => row.Trained));
            Assert.That(trained.Select(row => row.SkillId), Does.Contain("Arcana").And.Contain("Athletics"));
            Assert.That(Descendants(window.SheetTab).OfType<Label>().Select(label => label.Text),
                Does.Contain("Simple Weapons").And.Contain("Unarmored").And.Contain("Expert"));
            window.SheetTab.ShowSkills(false);
            Assert.That(skills, Is.EquivalentTo(CFSkills.Column1.Concat(CFSkills.Column2).Concat(CFSkills.Column3)));
            window.Close();
            CEntMan.DeleteEntity(hero);
        });
    }

    private static List<string> Headings(Control root) => Descendants(root).OfType<CollapsibleHeading>()
        .Select(heading => heading.Title!)
        .ToList();

    [Test]
    public async Task SpellPickerFoldsByRank()
    {
        await Client.WaitAssertion(() =>
        {
            var picker = new SpellSelectionPopup(3, CFSpellTradition.Arcane, Client.ProtoMan, null);
            Assert.That(Headings(picker), Is.EqualTo(new[] { CFSpellsTab.RankTitle(1), CFSpellsTab.RankTitle(2), CFSpellsTab.RankTitle(3) }));
            Assert.That(Descendants(picker).OfType<Collapsible>().All(fold => fold.BodyVisible));
        });
    }

    [Test]
    public async Task PreparationFoldStaysClosed()
    {
        await Client.WaitAssertion(() =>
        {
            var view = new CFPreparationView();
            var entries = new List<CFPreparationView.Entry>
            {
                new("a", "A", "One", "", () => new Control()),
                new("b", "B", "Two", "", () => new Control()),
            };
            view.Configure("t", "book", "plan", "hint", Robust.Shared.Maths.Color.White, entries);
            view.Selection(new(), 3, _ => true);
            Assert.That(Headings(view), Is.EqualTo(new[] { "One", "Two" }));

            view.SetGroupOpen("One", false);
            view.Selection(new(), 3, _ => true);
            var folds = Descendants(view).OfType<Collapsible>().ToList();
            Assert.That(folds[0].BodyVisible, Is.False);
            Assert.That(folds[1].BodyVisible);
        });
    }

    [Test]
    public async Task SheetRankTitleHasNoQuestionMarks()
    {
        await Client.WaitAssertion(() =>
        {
            var closed = CFSpellsTab.SectionTitle(true, 1, "2/3");
            var open = CFSpellsTab.SectionTitle(false, 1, "2/3");
            Assert.That(closed, Does.StartWith("+").And.Not.Contain("?"));
            Assert.That(open, Does.StartWith("\u2212").And.Not.Contain("?"));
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
    public async Task KitAndSpellbookCanRefreshTheirSelections()
    {
        await Client.WaitAssertion(() =>
        {
            var user = CEntMan.Spawn(null);
            var kit = CEntMan.AddComponent<CFPreparationKitComponent>(user);
            kit.Kind = CFKitKind.Sciences;
            kit.Recipes.Add("CFElixirOfLifeMinor");
            var tab = new CFAlchemyTab();
            Assert.That(tab.Refresh(user));
            var view = tab.Children.OfType<CFPreparationView>().Single();
            Assert.That(view.Commit.Disabled);
            view.Add!("0");
            Assert.That(view.Commit.Disabled, Is.False);
            kit.Used = 1;
            tab.Refresh(user);
            Assert.That(view.Commit.Disabled);

            var action = CEntMan.Spawn("CFRunicWeapon");
            var book = new CFSpellPreparationPopup();
            var row = new List<string?> { "RunicWeapon" };
            book.SetRoom(_ => row.Contains(null), new() { [1] = row });
            book.SetSpells(new() { new CFSheetSpell
            {
                Id = "RunicWeapon", Name = "Runic Weapon", Rank = 1, Action = action,
            } });
            book.OpenCentered();
            row[0] = null;
            book.RoomsChanged();
            book.Close();
            CEntMan.DeleteEntity(action);
            CEntMan.DeleteEntity(user);
        });
    }
}
