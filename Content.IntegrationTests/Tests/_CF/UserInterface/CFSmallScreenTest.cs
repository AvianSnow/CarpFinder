using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Character.Windows;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Robust.Shared.GameObjects;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF;
using Content.Shared.Humanoid.Markings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// Character setup on a small screen. A player on a Steam Deck, 1280 by 800, had feats and other pickers
/// cut off by the edge of the screen: every tab and every picker has to stay inside the window.
/// </summary>
[TestFixture]
[TestOf(typeof(HumanoidProfileEditor))]
public sealed class CFSmallScreenTest : GameTest
{
    /// <summary>
    /// A Steam Deck's screen, with the character list showing.
    /// </summary>
    [Test]
    public async Task EverythingFitsASteamDeck()
    {
        await CheckFits(new Vector2(1280, 800), listShown: true);
    }

    /// <summary>
    /// The same screen at 125% UI scale, with the character list hidden as it is once a character is picked.
    /// </summary>
    [Test]
    public async Task EverythingFitsASteamDeckAtALargerScale()
    {
        await CheckFits(new Vector2(1024, 640), listShown: false);
    }

    [Test]
    public async Task TheCharacterListHidesAndComesBack()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var controller = ui.GetUIController<LobbyUIController>();
        var old = cfg.GetCVar(CFCVars.CharacterListShown);

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                var gui = Descendants<CharacterSetupGui>(window).Single();
                var editor = Descendants<HumanoidProfileEditor>(window).Single();
                var button = editor.CharacterListButton;

                controller.ShowCharacterList(true);
                Assert.That(gui.CharacterList.Visible, Is.True);
                Assert.That(gui.CharacterListDivider.Visible, Is.True);
                Assert.That(button.Pressed, Is.True, "The button is lit while the list shows.");

                controller.ShowCharacterList(false);
                Assert.That(gui.CharacterList.Visible, Is.False, "Hidden, the builder has the whole width.");
                Assert.That(gui.CharacterListDivider.Visible, Is.False);
                Assert.That(button.Pressed, Is.False);
                Assert.That(cfg.GetCVar(CFCVars.CharacterListShown), Is.False, "And it stays hidden next time.");

                controller.ShowCharacterList(true);
                Assert.That(gui.CharacterList.Visible, Is.True, "The button is the way back to the list.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
                cfg.SetCVar(CFCVars.CharacterListShown, old);
            });
        }
    }

    private async Task CheckFits(Vector2 screen, bool listShown)
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<LobbyUIController>();
        var prototypes = Client.ResolveDependency<IPrototypeManager>();
        var markings = Client.ResolveDependency<MarkingManager>();

        await Client.WaitPost(() => controller.OpenCharacterSetupWindow());
        await Client.WaitRunTicks(1);

        DefaultWindow window = null!;
        HumanoidProfileEditor editor = null!;
        TabContainer tabs = null!;
        var outside = new List<string>();

        try
        {
            await Client.WaitPost(() =>
            {
                window = ui.WindowRoot.Children.OfType<DefaultWindow>()
                    .Single(w => Descendants<CharacterSetupGui>(w).Any());
                editor = Descendants<HumanoidProfileEditor>(window).Single();
                tabs = Descendants<TabContainer>(editor).First();

                // As the window is on that screen: filling it.
                window.SetSize = screen;
                LayoutContainer.SetPosition(window, Vector2.Zero);
                controller.ShowCharacterList(listShown, remember: false);
            });

            // The layout is only worked out on a real frame, so each state gets a few.
            async Task Check(string what, Action act)
            {
                await Client.WaitPost(act);
                await Client.WaitRunTicks(3);
                await Client.WaitPost(() =>
                {
                    var box = UIBox2.FromDimensions(window.GlobalPosition, window.Size);
                    FindOutside(window, box, what, outside);
                });
            }

            foreach (var hero in prototypes.EnumeratePrototypes<CFPremadeHeroPrototype>().OrderBy(h => h.ID))
            {
                await Check($"{hero.ID}", () => editor.SetProfile(CFPremadeHeroes.CreateProfile(prototypes, markings, hero), 0));

                for (var i = 0; i < tabs.ChildCount; i++)
                {
                    var tab = i;
                    await Check($"{hero.ID}, tab {tab}", () =>
                    {
                        if (tabs.GetTabVisible(tab))
                            tabs.CurrentTab = tab;
                    });
                }

                await Check($"{hero.ID}, ancestry", () =>
                {
                    tabs.CurrentTab = 0;
                    editor.ShowAncestrySelection();
                });
                await Check($"{hero.ID}, background", editor.ShowBackgroundSelection);
                await Check($"{hero.ID}, class", editor.ShowClassSelection);
                await Check($"{hero.ID}, heritage", editor.ShowHeritageSelection);
                await Check($"{hero.ID}, ancestry feat", () => editor.ShowAncestryFeatSelection(1));
                await Check($"{hero.ID}, class feat", () => editor.ShowClassFeatSelection(1));
                await Check($"{hero.ID}, job", editor.ShowJobSelection);
                await Check($"{hero.ID}, attribute boosts", editor.ShowBoostAssignment);
                await Check($"{hero.ID}, skill training", editor.ShowSkillTraining);
                await Check($"{hero.ID}, class skills", editor.ShowClassSkill);
                await Check($"{hero.ID}, languages", editor.ShowLanguages);
                await Client.WaitPost(editor.ClosePicker);
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.WindowRoot.Children.OfType<CharacterSetupGuiSavePanel>().SingleOrDefault()?.Close();
                controller.CloseCharacterSetupWindow();
            });
        }

        Assert.That(outside, Is.Empty,
            $"At {screen.X} by {screen.Y}, these are cut off by the edge of the window:\n{string.Join("\n", outside.Take(30))}");
    }

    /// <summary>
    /// Lists what reaches past the window's right or bottom edge. What is inside a scroll container can be
    /// scrolled to, so only the container itself is checked.
    /// </summary>
    internal static void FindOutside(Control control, UIBox2 box, string what, List<string> outside)
    {
        foreach (var child in control.Children)
        {
            if (!child.Visible)
                continue;

            var rect = UIBox2.FromDimensions(child.GlobalPosition, child.Size);
            if (rect.Right > box.Right + 1 || rect.Bottom > box.Bottom + 1)
            {
                outside.Add($"{what}: {child.Name ?? child.GetType().Name} in {control.Name ?? control.GetType().Name}, "
                            + $"{MathF.Max(0, rect.Right - box.Right):0} past the right, {MathF.Max(0, rect.Bottom - box.Bottom):0} past the bottom");
                // Its children are out with it.
                continue;
            }

            if (child is ScrollContainer)
                continue;

            FindOutside(child, box, what, outside);
        }
    }

    internal static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T found)
                yield return found;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }
}

/// <summary>
/// The in-game character window on a small screen: the sheet, spells, reactions, shop, Level Up and Daily tabs
/// all have to stay inside it. The Level Up tab is where feats are picked after level 1.
/// </summary>
[TestFixture]
[TestOf(typeof(CharacterWindow))]
public sealed class CFSmallScreenSheetTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSmallScreenTestHero
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
";

    [Test]
    public async Task TheSpellTrackerUpdatesWhenOnlyTheEvolutionSlotChanges()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid user = default;
        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnAttachedTo("CFSmallScreenTestHero", map.Local(0, 0));
            var books = SEntMan.System<CFSpellbookSystem>();
            books.AddEntry(user, "class:Sorcerer", CFSpellTradition.Divine, CFAbility.Charisma, prepared: false);
            books.SetSlots(user, "class:Sorcerer", new List<int> { 4, 3 });
            ProtoId<CFFeatPrototype> feat = "CFDivineEvolution";
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(feat));
        });
        await Pair.RunTicksSync(10);

        var hero = CEntMan.GetEntity(SEntMan.GetNetEntity(user));
        Content.Client.CF.Hud.CFSpellPips tracker = null!;
        void Check(string remaining)
        {
            tracker.SetBook(CEntMan.GetComponent<CFSpellbookComponent>(hero), null);
            Assert.That(CFSmallScreenTest.Descendants<Label>(tracker).Any(label => label.Text == $"Evolution 2 ({remaining}/1)"));
        }

        await Client.WaitAssertion(() =>
        {
            tracker = new Content.Client.CF.Hud.CFSpellPips();
            Check("1");
        });
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<CFSpellbookComponent>(user);
            book.Entries[0].EvolutionSpent = true;
            SEntMan.Dirty(user, book);
        });
        await Pair.RunTicksSync(8);
        await Client.WaitAssertion(() => Check("0"));
    }

    [Test]
    public async Task TheSpellsTabSwitchesBetweenClassAndArchetypeBooks()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid user = default;
        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnAttachedTo("CFSmallScreenTestHero", map.Local(0, 0));
            var books = SEntMan.System<CFSpellbookSystem>();
            books.AddEntry(user, "class:Bard", CFSpellTradition.Occult, CFAbility.Charisma, prepared: false);
            books.SetSlots(user, "class:Bard", new List<int> { 2 });
            books.AddEntry(user, "archetype:Wizard", CFSpellTradition.Arcane, CFAbility.Intelligence, prepared: true);
            books.SetSlots(user, "archetype:Wizard", new List<int> { 1 });
            books.AddToRepertoire(user, "Fear", "archetype:Wizard");
        });
        await Pair.RunTicksSync(10);

        var hero = CEntMan.GetEntity(SEntMan.GetNetEntity(user));
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        Content.Client.CF.Character.CFSpellsTab tab = null!;
        await Client.WaitPost(() =>
        {
            tab = new Content.Client.CF.Character.CFSpellsTab();
            ui.WindowRoot.AddChild(tab);
            tab.Update(hero);
        });

        try
        {
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var menu = CFSmallScreenTest.Descendants<OptionButton>(tab).Single();
                var prepare = CFSmallScreenTest.Descendants<Button>(tab).Single(button => button.Name == "PrepareButton");
                Assert.That(menu.ItemCount, Is.EqualTo(2));
                Assert.That(menu.SelectedId, Is.Zero);
                Assert.That(prepare.Visible, Is.False);
                tab.SelectEntry(1);
            });
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var menu = CFSmallScreenTest.Descendants<OptionButton>(tab).Single();
                var prepare = CFSmallScreenTest.Descendants<Button>(tab).Single(button => button.Name == "PrepareButton");
                Assert.That(menu.SelectedId, Is.EqualTo(1));
                Assert.That(prepare.Visible);
                Assert.That(CFSmallScreenTest.Descendants<Content.Client.CF.Character.CFSpellSlotTarget>(tab).Count(),
                    Is.EqualTo(1));
                tab.SelectEntry(99);
                Assert.That(menu.SelectedId, Is.EqualTo(1));
                tab.SelectEntry(0);
            });
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var prepare = CFSmallScreenTest.Descendants<Button>(tab).Single(button => button.Name == "PrepareButton");
                Assert.That(prepare.Visible, Is.False);
                Assert.That(CFSmallScreenTest.Descendants<Content.Client.CF.Character.CFSpellSlotTarget>(tab), Is.Empty);
            });
        }
        finally
        {
            await Client.WaitPost(() => tab.Orphan());
        }
    }

    [Test]
    public async Task TheSheetFitsASteamDeck()
    {
        await CheckFits(new Vector2(1280, 800));
    }

    [Test]
    public async Task TheSheetFitsASteamDeckAtALargerScale()
    {
        await CheckFits(new Vector2(1024, 640));
    }

    [Test]
    public async Task AWindowLargerThanTheScreenShrinksToIt()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var window = new CharacterWindow();
            try
            {
                Assert.That(window.MinSize.X, Is.LessThanOrEqualTo(1024), "It can be made to fit a small screen.");
                Assert.That(window.MinSize.Y, Is.LessThanOrEqualTo(640));

                window.SetSize = ui.WindowRoot.Size + new Vector2(200, 200);
                window.OpenCentered();
                Assert.That(window.SetSize, Is.EqualTo(ui.WindowRoot.Size), "Opened, it is no larger than the screen.");
            }
            finally
            {
                window.Close();
            }
        });
    }

    private async Task CheckFits(Vector2 screen)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var outside = new List<string>();

        // Each hero a level further on, so the Level Up tab asks for every kind of pick.
        var heroes = new List<(string Name, EntityUid Uid)>();
        await Server.WaitPost(() =>
        {
            var prototypes = Server.ProtoMan;
            var markings = Server.ResolveDependency<MarkingManager>();
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var experience = SEntMan.System<CFExperienceSystem>();
            var index = 0;
            foreach (var hero in prototypes.EnumeratePrototypes<CFPremadeHeroPrototype>().OrderBy(h => h.ID))
            {
                var uid = SEntMan.SpawnAttachedTo("CFSmallScreenTestHero", map.Local(0, 0));
                spawn.ApplyBuild(uid, CFPremadeHeroes.CreateProfile(prototypes, markings, hero));
                var levels = index++ % 4;
                for (var i = 0; i < levels; i++)
                    experience.AddXpAndLevelUp(uid, CFExperienceComponent.XpPerLevel);
                experience.AddXp(uid, CFExperienceComponent.XpPerLevel);
                heroes.Add(($"{hero.ID} at level {levels + 1}", uid));
            }
        });
        await Pair.RunTicksSync(10);

        var levelUpTabsSeen = 0;
        CharacterWindow window = null!;
        await Client.WaitPost(() =>
        {
            window = new CharacterWindow();
            window.OpenCentered();
            window.SetSize = screen;
            LayoutContainer.SetPosition(window, Vector2.Zero);
            window.SetShopVisible(true);
            window.SetDailyVisible(true);
            Assert.That(CFSmallScreenTest.Descendants<EntityPrototypeView>(window.ShopTab), Is.Empty,
                "The hidden shop should not spawn item previews when the sheet opens.");
        });

        try
        {
            foreach (var (name, uid) in heroes)
            {
                var clientHero = CEntMan.GetEntity(SEntMan.GetNetEntity(uid));
                Assert.That(CEntMan.HasComponent<CFExperienceComponent>(clientHero), Is.True, "The hero reached the client.");

                for (var tab = 0; tab < 7; tab++)
                {
                    var index = tab;
                    await Client.WaitPost(() =>
                    {
                        window.SheetTab.Update(clientHero);
                        window.SpellsTab.Update(clientHero);
                        window.ReactionsTab.Update(clientHero);
                        window.LevelUpTab.Update(clientHero);
                        window.DailyTab.Update(clientHero);
                        window.Tabs.CurrentTab = index;
                    });
                    await Pair.RunTicksSync(3);
                    await Client.WaitPost(() =>
                    {
                        var box = UIBox2.FromDimensions(window.GlobalPosition, window.Size);
                        CFSmallScreenTest.FindOutside(window, box, $"{name}, tab {index}", outside);

                        if (window.Tabs.GetChild(index) == window.ShopTab)
                        {
                            Assert.That(window.ShopTab.ListingCount, Is.Positive);
                            Assert.That(CFSmallScreenTest.Descendants<EntityPrototypeView>(window.ShopTab).Count(),
                                Is.EqualTo(window.ShopTab.ListingCount), "Each listing has one preview when the shop opens.");
                        }

                        if (window.Tabs.GetChild(index) == window.LevelUpTab)
                        {
                            Assert.That(window.LevelUpTab.Width, Is.GreaterThan(100), "The tab was laid out.");
                            var picks = CFSmallScreenTest.Descendants<Button>(window.LevelUpTab).Count(b => b.Visible);
                            Assert.That(picks, Is.GreaterThan(1), $"{name} has a level to take, so the tab shows its picks.");
                            levelUpTabsSeen++;
                        }
                    });
                }
            }
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }

        Assert.That(levelUpTabsSeen, Is.EqualTo(heroes.Count), "Every hero's Level Up tab was looked at.");
        Assert.That(outside, Is.Empty,
            $"At {screen.X} by {screen.Y}, these are cut off by the edge of the window:\n{string.Join("\n", outside.Take(30))}");
    }
}
