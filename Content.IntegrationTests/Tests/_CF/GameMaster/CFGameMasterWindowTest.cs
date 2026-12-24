#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Character;
using Content.Client.CF.GameMaster;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF.UserInterface;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>The GM panel's window on the client: it fits a small screen, and its sheet does not roll.</summary>
[TestFixture]
[TestOf(typeof(CFGameMasterWindow))]
public sealed class CFGameMasterWindowTest : GameTest
{
    private static CFGameMasterEuiState SampleState(NetEntity? shown = null)
    {
        var rows = new List<CFGmPlayerRow>();
        string[] names = { "Mira Thornwood", "Brakka Ironhide", "Sel of the Long Road", "Pip", "Ondrel Vask", "Ysolde Marchbanks-Fairweather" };
        for (var i = 0; i < names.Length; i++)
        {
            var request = i == 1 ? new CFGmRequest(7, 3, CFLevelSlot.SkillIncrease, "Athletics", "Nature") : null;
            var entity = i == 1 && shown is { } net ? net : new NetEntity(100 + i);
            rows.Add(new CFGmPlayerRow(entity, names[i], "player" + i, "Human", "SkilledHuman",
                "cf-background-acrobat", "Fighter", 3 + i, 20 + i, 40, 2450 + i * 100, 5230, i % 2 == 0 ? "Adventurers" : null, request));
        }

        return new CFGameMasterEuiState(rows, rows[1].Entity, "Gave 100 XP to Brakka Ironhide.", FighterBuild(), "Human");
    }

    [Test]
    [TestCase(1280, 800)]
    [TestCase(1024, 640)]
    public async Task TheWindowFitsSmallScreens(int width, int height)
    {
        CFGameMasterWindow window = null!;
        var outside = new List<string>();
        await Client.WaitPost(() =>
        {
            window = new CFGameMasterWindow();
            window.OpenCentered();
            window.SetSize = new Vector2(width, height);
            LayoutContainer.SetPosition(window, Vector2.Zero);
            // A body the client knows, so the sheet is drawn and laid out too.
            var body = FighterBody();
            window.SetState(SampleState(Client.EntMan.GetNetEntity(body)), Client.EntMan);
            Assert.That(window.EditTab.Edited, Is.Not.Null, "The edit tab is filled in from the state's build.");
            Assert.That(window.Sheet.Visible, Is.True, "The chosen character's sheet is shown.");
        });

        try
        {
            for (var tab = 0; tab < window.Tabs.ChildCount; tab++)
            {
                var current = tab;
                await Client.WaitPost(() => window.Tabs.CurrentTab = current);
                await Pair.RunTicksSync(3);
                await Client.WaitPost(() =>
                    CFSmallScreenTest.FindOutside(window, UIBox2.FromDimensions(window.GlobalPosition, window.Size), $"tab {current}", outside));
            }
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }

        Assert.That(outside, Is.Empty, $"At {width} by {height}, cut off:\n{string.Join("\n", outside)}");
    }

    [Test]
    public async Task TheApprovalsListTheRequests()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFGameMasterWindow();
            window.SetState(SampleState(), Client.EntMan);
            var resolved = new List<(int, bool)>();
            window.OnResolve += (number, approve) => resolved.Add((number, approve));

            Assert.That(window.ApprovalCount, Is.EqualTo(1));
            Assert.That(window.ApprovalLines, Has.Some.Contains("Level 3"));
            window.Resolve(7, true);
            Assert.That(resolved, Is.EqualTo(new[] { (7, true) }));
        });
    }

    [Test]
    public async Task TheApprovalsNameFeatsAndSkillsAsPlayersSeeThem()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CFGameMasterWindow();
            var request = new CFGmRequest(8, 3, CFLevelSlot.GeneralFeat, "CFCooperativeNature", "Athletics");
            var row = new CFGmPlayerRow(new NetEntity(100), "Mira", "player", "Human", "", "cf-background-acrobat", "Fighter",
                3, 20, 40, 2450, 0, null, request);
            window.SetState(new CFGameMasterEuiState(new() { row }, null, null), Client.EntMan);

            Assert.That(window.ApprovalLines, Has.Some.Contains("Cooperative Nature"));
            Assert.That(window.ApprovalLines, Has.None.Contains("CFCooperativeNature"), "Not the prototype id.");
        });
    }

    private static CFCharacterBuildData FighterBuild() => new()
    {
        Background = "cf-background-acrobat",
        Class = "Fighter",
        ClassChoices = new() { "FighterStrength", "FighterAthletics" },
    };

    /// <summary>A body the client knows, so the sheet is drawn.</summary>
    private EntityUid FighterBody()
    {
        var body = Client.EntMan.Spawn("MobHuman");
        Client.EntMan.EnsureComponent<CFExperienceComponent>(body).Build = FighterBuild();
        return body;
    }

    [Test]
    public async Task ApplyIsDisabledUntilTheBuildIsCompleteAndAsksTwice()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CFGmEditTab();
            tab.Load("Mira", 1, 0, FighterBuild(), "Human");
            Assert.That(tab.ApplyButton.Disabled, Is.True, "Nothing changed, nothing to apply.");

            tab.SetClass("Wizard");
            Assert.That(tab.ApplyButton.Disabled, Is.True, "A Wizard with no school or thesis is not complete.");

            tab.SetClassChoice("cf-class-choice-school", "SchoolBattleMagic");
            tab.SetClassChoice("cf-class-choice-thesis", "ThesisSpellBlending");
            Assert.That(tab.ApplyButton.Disabled, Is.False);

            var sent = new List<string>();
            tab.OnApply += (build, species) => sent.Add($"{build.Class}:{species}");
            tab.Apply();
            Assert.That(sent, Is.Empty, "The first click only asks.");
            tab.Apply();
            Assert.That(sent, Is.EqualTo(new[] { "Wizard:Human" }));
        });
    }

    [Test]
    public async Task AnUpdateDoesNotWipeAnEditInProgress()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CFGmEditTab();
            tab.Load("Mira", 1, 0, FighterBuild(), "Human");
            tab.SetBackground("cf-background-acolyte");

            // The character earns XP: the server sends its state again with the same build.
            tab.Load("Mira", 1, 200, FighterBuild(), "Human");
            Assert.That(tab.Edited?.Background?.Id, Is.EqualTo("cf-background-acolyte"), "The GM's pick stays.");
            Assert.That(tab.PreviewLabel.Text, Does.Contain("200"), "The preview follows the XP.");
        });
    }

    [Test]
    public async Task ThePreviewNamesTheLevelsToRetake()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CFGmEditTab();
            tab.Load("Mira", 3, 2450, FighterBuild(), "Human");
            Assert.That(tab.PreviewLabel.Text, Does.Contain("levels 2 to 3").And.Contain("2450"));

            var other = new CFGmEditTab();
            other.Load("Mira", 1, 300, FighterBuild(), "Human");
            Assert.That(other.PreviewLabel.Text, Does.Not.Contain("levels"), "Nothing to take again at level 1.");
        });
    }

    [Test]
    public async Task TheSpellsAreGroupedByRankAndFold()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CFGmSpellsTab();
            var ranks = tab.Ranks;
            Assert.That(ranks, Is.Not.Empty);
            Assert.That(ranks, Is.Ordered, "Cantrips first, then rank 1, rank 2 and up.");
            Assert.That(ranks[0], Is.EqualTo(0));
            Assert.That(tab.SectionTitle(0), Does.Contain("Cantrips"));
            Assert.That(tab.SectionTitle(1), Does.Contain("Rank 1"));
            Assert.That(ranks.All(rank => !tab.IsOpen(rank)), "Every rank starts folded.");
            Assert.That(tab.RowCount(1), Is.EqualTo(0), "A folded rank builds no rows.");

            tab.SetOpen(1, true);
            Assert.That(tab.RowCount(1), Is.GreaterThan(0), "Opening a rank lists its spells.");

            tab.Search("Grease");
            Assert.That(tab.IsOpen(1), Is.True, "A search opens the ranks it finds something in.");
            Assert.That(tab.RowCount(1), Is.EqualTo(1));
            Assert.That(tab.IsVisible(0), Is.False, "Ranks with nothing found are hidden.");

            var granted = new List<string>();
            tab.OnGrant += granted.Add;
            tab.Grant("Grease");
            Assert.That(granted, Is.EqualTo(new[] { "Grease" }));
        });
    }

    [Test]
    public async Task TheBuildSummaryFoldsFeatsAndClassFeatures()
    {
        await Client.WaitAssertion(() =>
        {
            var build = FighterBuild();
            build.ClassFeat = "CFCombatAssessmentFighter";
            var view = new CFGmBuildView();
            view.Show(build, "Human", 1);

            Assert.That(view.SectionTitles, Has.Some.Contains("Feats"));
            Assert.That(view.SectionTitles, Has.Some.Contains("Class features"));
            Assert.That(view.SectionTitles, Has.Some.Contains("Ancestry"));
            Assert.That(view.AllFolded, Is.True, "Every section starts folded.");

            var feats = view.Entries("Feats");
            Assert.That(feats, Has.Some.Contains("Combat Assessment"));
            Assert.That(view.Entries("Class features"), Is.Not.Empty, "A Fighter has level 1 class features.");
            Assert.That(view.EntriesAreFolds, Is.True, "Each feat and feature opens to its own text.");
        });
    }

    [Test]
    public async Task TheEditTabFoldsAndOffersEveryLevelOnePick()
    {
        await Client.WaitAssertion(() =>
        {
            var tab = new CFGmEditTab();
            tab.Load("Mira", 1, 0, FighterBuild(), "Human");

            Assert.That(tab.SectionTitles, Is.EqualTo(new[] { "Origin", "Background", "Class", "Ability boosts", "Spells" }));
            Assert.That(tab.IsOpen("Origin"), Is.True, "The first section starts open.");
            Assert.That(tab.IsOpen("Ability boosts"), Is.False);

            tab.SetOpen("Ability boosts", true);
            tab.SetFreeBoost(0, CFAbility.Strength);
            Assert.That(tab.IsOpen("Ability boosts"), Is.True, "Editing inside a section keeps it open.");
            Assert.That(tab.Edited!.FreeBoosts, Does.Contain(CFAbility.Strength));
            Assert.That(tab.ApplyButton.Disabled, Is.False, "A boost is a change to apply.");

            tab.SetClassSkill(0, "Intimidation");
            Assert.That(tab.Edited.ClassTrainedSkills.Select(s => s.Id), Does.Contain("Intimidation"));
            tab.SetAncestryFeat("CFCooperativeNature");
            Assert.That(tab.Edited.AncestryFeat?.Id, Is.EqualTo("CFCooperativeNature"));
            Assert.That(tab.ClassSkillSlots, Is.GreaterThan(0), "A Fighter picks class skills.");

            tab.SetClass("Wizard");
            Assert.That(tab.SpellSlots(0), Is.GreaterThan(0), "A Wizard picks cantrips.");
            tab.SetSpell(0, 0, "Light");
            Assert.That(tab.Edited.Spells.Exists(p => p.Rank == 0 && p.Spell.Id == "Light"), Is.True);
        });
    }

    [Test]
    public async Task AReadOnlySheetDoesNotRoll()
    {
        await Client.WaitAssertion(() =>
        {
            var sheet = new CFCharacterSheetTab { ReadOnly = true };
            Assert.That(sheet.TryRoll("Athletics", 5), Is.False);
        });
    }
}

/// <summary>The GM button on the top bar is only there for an admin.</summary>
[TestFixture]
public sealed class CFGameMasterButtonTest : InteractionTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, DummyTicker = false };

    [Test]
    public async Task TheButtonIsForAdminsOnly()
    {
        MenuButton? button = null;
        await Client.WaitAssertion(() =>
        {
            button = Client.ResolveDependency<IUserInterfaceManager>().GetActiveUIWidgetOrNull<GameTopMenuBar>()?.CFGameMasterButton;
            Assert.That(button, Is.Not.Null);
            Assert.That(button!.Visible, Is.True, "The test player is an admin.");
        });

        await Server.WaitPost(() => Server.ResolveDependency<IAdminManager>().DeAdmin(ServerSession!));
        await RunTicks(5);
        await Client.WaitAssertion(() => Assert.That(button!.Visible, Is.False, "Not an admin: no GM button."));
    }
}
