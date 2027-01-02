using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Hud;
using Content.Client.CF.Hud.Side;
using Content.Client.Chat.UI;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.CCVar;
using Content.Shared.CF;
using Content.Shared.CF.Combat;
using Content.Shared.Chat;
using Content.Server.Administration.Managers;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Hud;

/// <summary>The three layouts with the HUD down the left side, and the grid of body alerts every layout has.</summary>
[TestFixture]
[TestOf(typeof(CFSideGameScreen))]
public sealed class CFSideHudTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    private static readonly string[] Alerts = { "Debug1", "Debug2", "Debug3", "Debug4", "Debug5", "Debug6" };

    private static CFSideGameScreen Make(ScreenType layout)
    {
        return layout switch
        {
            ScreenType.Rack => new CFRackGameScreen(),
            ScreenType.FullView => new CFFullViewGameScreen(),
            _ => new CFTwoSidesGameScreen(),
        };
    }

    [Test]
    public void AlertsTakeMoreColumnsWhenTheyWouldLeaveTheScreen()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFAlertGrid.ColumnsFor(1, 700f), Is.EqualTo(2));
            Assert.That(CFAlertGrid.ColumnsFor(6, 192f), Is.EqualTo(2), "Two by three.");
            Assert.That(CFAlertGrid.ColumnsFor(7, 192f), Is.EqualTo(3), "A seventh needs a third column.");
            Assert.That(CFAlertGrid.ColumnsFor(5, 10f), Is.EqualTo(5), "With no room at all they lie in one row.");
        });
    }

    [Test]
    public void TheBarsLeaveRoomForTheGame()
    {
        var tiles = new Vector2(21f, 15f);
        Assert.Multiple(() =>
        {
            Assert.That(CFSideGameScreen.BarWidths(ScreenType.FullView, new Vector2(1920f, 1080f), tiles, 440f), Is.EqualTo((408f, 0f)),
                "Full View covers just what the game does not draw on.");
            Assert.That(CFSideGameScreen.BarWidths(ScreenType.Rack, new Vector2(1920f, 1080f), tiles, 440f), Is.EqualTo((372f, 440f)));
            Assert.That(CFSideGameScreen.BarWidths(ScreenType.Rack, new Vector2(1280f, 800f), tiles, 440f), Is.EqualTo((372f, 300f)),
                "The chat gives way on a small screen.");
            Assert.That(CFDeckLayout.Fit(129f), Is.EqualTo(2), "Two rows of 130, rounded down by a UI scale of 75%.");
            Assert.That(CFDeckLayout.Fit(120f), Is.EqualTo(1));
            Assert.That(CFDeckStack.Share(new[] { 3, 2, 4 }, 0), Is.EqualTo(new[] { 1, 1, 1 }), "Every section has a row.");
            Assert.That(CFDeckStack.Share(new[] { 3, 2, 4 }, 3), Is.EqualTo(new[] { 2, 1, 3 }), "The one with the most out of sight comes first.");
            Assert.That(CFDeckStack.Share(new[] { 1, 1, 1 }, 2), Is.EqualTo(new[] { 1, 1, 3 }), "What nobody needs goes to the hotbar.");
        });
    }

    /// <summary>Nothing reaches past its bar's edge, at usual screen sizes, with the gear folded and not.</summary>
    [Test]
    public async Task EverythingFitsInsideItsBar()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var old = cfg.GetCVar(CFCVars.HudGearOpen);
        await Client.WaitAssertion(() =>
        {
            try
            {
                foreach (var layout in new[] { ScreenType.Rack, ScreenType.FullView, ScreenType.TwoSides })
                foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(2560, 1440), new Vector2(1280, 800), new Vector2(1024, 640) })
                foreach (var open in new[] { true, false })
                {
                    cfg.SetCVar(CFCVars.HudGearOpen, open ? layout.ToString() : "");
                    var screen = Make(layout);
                    screen.FitBars(size);
                    ui.RootControl.AddChild(screen);
                    try
                    {
                        var hud = screen.Hud;
                        hud.SetCombatant(true);
                        hud.Defenses.Visible = true;
                        hud.Status.Set(new List<CFHudStatus>
                        {
                            new("Shield raised", true), new("Frightened 1", false), new("Animal Form: Cat", true),
                            new("Your cover +2 AC", true), new("MAP -5", false), new("Dim light", true),
                        });
                        foreach (var tab in Enum.GetValues<CFDeckTab>())
                            hud.Deck.SelectTab(tab);
                        hud.Deck.SelectTab(CFDeckTab.All);

                        screen.Measure(size);
                        screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

                        var name = $"{layout} at {size.X}x{size.Y}, gear {(open ? "open" : "folded")}";
                        Assert.That(hud.GearOpen, Is.EqualTo(open), name);
                        Inside(screen.LeftBar, name);
                        if (screen.RightBar.Visible)
                            Inside(screen.RightBar, name);
                        Inside(hud.Deck, name);
                        Assert.That(hud.Deck.LockButton.GlobalPosition.X + hud.Deck.LockButton.Width,
                            Is.LessThanOrEqualTo(hud.Deck.GlobalPosition.X + hud.Deck.Width - 6f), $"{name}: the lock is inside the frame.");

                        var game = screen.ViewportContainer.Width;
                        if (layout == ScreenType.FullView && size.X == 1920)
                            Assert.That(game, Is.EqualTo(1512f).Within(1f), "All 21 tiles stay in view.");

                        if (size.Y >= 1080 && !open)
                            Assert.That(hud.Height, Is.LessThanOrEqualTo(size.Y + 0.5f), $"{name}: nothing to scroll.");
                    }
                    finally
                    {
                        screen.Orphan();
                    }
                }
            }
            finally
            {
                cfg.SetCVar(CFCVars.HudGearOpen, old);
            }
        });
    }

    /// <summary>On a tall screen the hotbar under The Rack's basic actions fills the room they leave.</summary>
    [Test]
    public async Task TheRacksHotbarFillsTheBasicTab()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            // 1920 by 1080 at a UI scale of 75%.
            var size = new Vector2(2560, 1440);
            var screen = Make(ScreenType.Rack);
            screen.FitBars(size);
            ui.RootControl.AddChild(screen);
            try
            {
                screen.Hud.SetCombatant(true);
                screen.Measure(size);
                screen.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                var hotbar = (CFActionGrid) screen.Hud.Deck.FindControl<ActionsBar>("Bar").ActionsContainer;
                Assert.That(hotbar.VisibleColumns, Is.EqualTo(5));
                Assert.That(hotbar.VisibleRows, Is.GreaterThanOrEqualTo(8), "All 40 slots.");
            }
            finally
            {
                screen.Orphan();
            }
        });
    }

    /// <summary>Goes through every layout in a round: the slots, hands and alerts must turn up in each, and in stock's after.</summary>
    [Test]
    public async Task ALayoutCanBeChangedInPlay()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitPost(() =>
        {
            var players = Server.ResolveDependency<IPlayerManager>();
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>().ControlMob(players.Sessions.Single().UserId, player);
            foreach (var alert in Alerts)
                SEntMan.System<AlertsSystem>().ShowAlert(player, alert);
        });
        await RunTicksSync(60);

        var layouts = new[]
        {
            ScreenType.CarpFinder, ScreenType.Default, ScreenType.CarpFinder, ScreenType.Separated, ScreenType.Rack, ScreenType.Default,
            ScreenType.FullView, ScreenType.TwoSides, ScreenType.CarpFinder, ScreenType.Rack, ScreenType.Separated, ScreenType.Default,
        };
        foreach (var layout in layouts)
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout.ToString()));
            await Client.WaitRunTicks(3);
            await Client.WaitAssertion(() =>
            {
                var screen = ui.ActiveScreen!;
                var vanilla = layout == ScreenType.Default;
                var hud = screen.GetWidget<CFGameHud>();
                var hands = vanilla ? screen.GetWidget<HotbarGui>()!.HandContainer : hud!.Hands;
                Assert.Multiple(() =>
                {
                    Assert.That(hud == null, Is.EqualTo(vanilla), $"{layout}: our HUD");
                    Assert.That(screen.GetWidget<CFVanillaHud>() != null, Is.EqualTo(vanilla), $"{layout}: the strip of hit points");
                    Assert.That(hands.VisibleInTree, Is.True, $"{layout}: the hands are on show");
                    Assert.That(screen.GetWidget<ActionsBar>(), Is.Not.Null, $"{layout}: the hotbar");
                    Assert.That(screen.GetWidget<HotbarGui>(), Is.Not.Null, $"{layout}: open bags");
                    Assert.That(screen.GetWidget<InventoryGui>(), Is.Not.Null, $"{layout}: the inventory key");
                    Assert.That(screen.GetWidget<GameTopMenuBar>(), Is.Not.Null, $"{layout}: the menu");
                    Assert.That(screen.GetWidget<MainViewport>(), Is.Not.Null, $"{layout}: the game");
                    Assert.That(hands.GetButtons().Count(), Is.EqualTo(2), $"{layout}: hands");
                });

                var alerts = screen.GetWidget<AlertsUI>()!;
                var shown = alerts.AlertContainer.Children.OfType<AlertControl>().Select(alert => alert.Alert.ID);
                Assert.That(shown, Is.SupersetOf(Alerts), $"{layout}: every alert");

                Control root = screen is CFSideGameScreen ? hud! : screen;
                var slots = Descendants<SlotButton>(root).Select(slot => slot.SlotName).ToList();
                foreach (var slot in new[] { "head", "jumpsuit", "shoes", "belt", "back", "pocket1", "pocket2", "suitstorage", "id" })
                    Assert.That(slots.Count(name => name == slot), Is.EqualTo(1), $"{layout}: one {slot} slot");

                if (screen is not CFSideGameScreen)
                    return;

                var open = hud!.GearOpen;
                ui.GetUIController<InventoryUIController>().ToggleInventoryBar();
                hud.ToggleGear();
                Assert.That(hud.GearOpen, Is.EqualTo(open), "The key and the heading turn the same gear.");
                hud.ToggleGear();
                Assert.That(hud.GearOpen, Is.Not.EqualTo(open));
            });
        }

        await Client.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue);
            cfg.SetCVar(CFCVars.HudGearOpen, CFCVars.HudGearOpen.DefaultValue);
        });
    }

    /// <summary>
    /// Stock's layout has our hit points and actions above the hands, or where the hands would be for a beast with none,
    /// and not for a ghost. Its action bar runs down from the top left, as stock's does.
    /// </summary>
    [Test]
    public async Task StocksLayoutShowsHitPointsAndActions()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, nameof(ScreenType.Default)));
        try
        {
            foreach (var (body, hands, shown) in new[] { ("CFMobWolf", false, true), ("CFMobGoblinWarriorMelee", true, true), ("MobObserver", false, false) })
            {
                await Server.WaitPost(() =>
                {
                    var player = SEntMan.SpawnAttachedTo(body, map.Local(0, 0));
                    SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                        .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
                });
                await RunTicksSync(60);
                await Client.WaitAssertion(() =>
                {
                    var screen = ui.ActiveScreen!;
                    var vitals = screen.GetWidget<CFVanillaHud>()!;
                    Assert.That(vitals.Strip.VisibleInTree, Is.EqualTo(shown), $"{body}: the strip");
                    if (!shown)
                        return;

                    Assert.That(vitals.ActionPips.Visible, Is.True, $"{body}: actions");
                    Assert.That(vitals.HpBar.ToolTip, Is.Not.Null.And.Not.Empty, $"{body}: hit points");
                    var row = screen.GetWidget<HotbarGui>()!.HandContainer;
                    Assert.That(row.VisibleInTree, Is.EqualTo(hands), $"{body}: hands");
                    if (hands)
                        Assert.That(vitals.Strip.GlobalPosition.Y + vitals.Strip.Height, Is.LessThanOrEqualTo(row.GlobalPosition.Y + 1f), $"{body}: above the hands");

                    Assert.That(vitals.Strip.GlobalPosition.Y + vitals.Strip.Height, Is.LessThanOrEqualTo(screen.Height), $"{body}: on the screen");

                    var bar = screen.GetWidget<ActionsBar>()!.ActionsContainer;
                    var slots = bar.Children.OfType<ActionButton>().ToList();
                    Assert.That(slots[1].Position.X, Is.EqualTo(slots[0].Position.X), $"{body}: the action bar runs down");
                    Assert.That(slots[1].Position.Y, Is.GreaterThan(slots[0].Position.Y));
                });
            }
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    /// <summary>A HUD theme chosen in a round dresses the slots already there, and a layout that is gone is ours.</summary>
    [Test]
    public async Task AHudThemeChosenInPlayDressesTheSlots()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitPost(() =>
        {
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
        });
        await RunTicksSync(60);
        var oldTheme = cfg.GetCVar(Robust.Shared.CVars.InterfaceTheme);
        try
        {
            foreach (var (layout, theme, ours) in new[]
                     {
                         (nameof(ScreenType.Default), "SS14AshenTheme", false), ("NoSuchLayout", "SS14RetroTheme", false),
                         ("NoSuchLayout", CFHudPalette.CarpFinderTheme, true), (nameof(ScreenType.Rack), "SS14PlasmafireTheme", false),
                     })
            {
                await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout));
                await Client.WaitRunTicks(5);
                await Client.WaitPost(() => cfg.SetCVar(Robust.Shared.CVars.InterfaceTheme, theme));
                await Client.WaitRunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    if (layout == "NoSuchLayout")
                        Assert.That(ui.ActiveScreen, Is.InstanceOf<CFCarpFinderGameScreen>());

                    var belt = Descendants<SlotButton>(ui.ActiveScreen!).First(slot => slot.SlotName == "belt");
                    var stock = ui.CurrentTheme.ResolveTexture("Slots/belt");
                    Assert.That(belt.ButtonRect.Texture == stock, Is.EqualTo(!ours), $"{theme} on {layout}");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue);
                cfg.SetCVar(Robust.Shared.CVars.InterfaceTheme, oldTheme);
            });
        }
    }

    /// <summary>The deck's lock has its button on the deck, so a layout without one is never locked.</summary>
    [Test]
    public async Task TheDecksLockOnlyCountsWhereThereIsADeck()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitPost(() =>
        {
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
        });
        await RunTicksSync(30);
        var actions = ui.GetUIController<ActionUIController>();
        var old = actions.CFLocked;
        try
        {
            foreach (var layout in new[] { ScreenType.CarpFinder, ScreenType.Default, ScreenType.Rack })
            {
                await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout.ToString()));
                await Client.WaitRunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    actions.CFLocked = true;
                    Assert.That(actions.CFLocked, Is.EqualTo(layout != ScreenType.Default), $"{layout}");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                actions.CFLocked = old;
                cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue);
            });
        }
    }

    /// <summary>The action bar keeps its buttons as its owner changes, so a ghost must not wear the dead caster's costs.</summary>
    [Test]
    public async Task AGhostsActionsInStocksLayoutLoseTheBodysCosts()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        var user = Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        await Server.WaitPost(() =>
        {
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(player);
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>().ControlMob(user, player);
            for (var i = 0; i < 12; i++)
                SEntMan.System<SharedActionsSystem>().AddAction(player, "CFLight");
        });
        await RunTicksSync(30);

        List<(ActionButton Button, bool Cost)> Buttons()
        {
            return ui.ActiveScreen!.GetWidget<ActionsBar>()!.ActionsContainer.Children.OfType<ActionButton>()
                .Where(button => button.Action != null)
                .Select(button => (button, button.Children.OfType<CFActionOverlay>().Any(overlay => overlay.ShowsCost)))
                .ToList();
        }

        try
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, nameof(ScreenType.Default)));
            await Client.WaitRunTicks(30);
            await Client.WaitAssertion(() => Assert.That(Buttons().Count(slot => slot.Cost), Is.EqualTo(12), "The spells' costs."));

            await Server.WaitPost(() =>
            {
                var ghost = SEntMan.SpawnAttachedTo("MobObserver", map.Local(0, 0));
                SEntMan.System<Content.Shared.Mind.SharedMindSystem>().ControlMob(user, ghost);
            });
            await RunTicksSync(30);
            await Client.WaitRunTicks(30);
            await Client.WaitAssertion(() =>
            {
                var slots = Buttons();
                Assert.That(slots, Is.Not.Empty, "A ghost has actions.");
                Assert.That(slots.Count(slot => slot.Cost), Is.Zero);
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    /// <summary>
    /// A new layout brings a new top bar, which must hide what a player may not use. An admin who gives up their rights
    /// loses the buttons at once, and has them back with the rights, in the same layout and in the next.
    /// </summary>
    [Test]
    public async Task TheTopBarsAdminButtonsFollowTheRightsInEveryLayout()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var admins = Server.ResolveDependency<IAdminManager>();
        var session = Server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var all = new[] { "AdminButton", "CFGameMasterButton", "SandboxButton" };

        async Task Check(string[] expected, string when)
        {
            await Client.WaitAssertion(() =>
            {
                var bar = Descendants<GameTopMenuBar>(ui.ActiveScreen!).Single();
                Assert.That(Descendants<MenuButton>(bar).Where(button => button.Visible && all.Contains(button.Name)).Select(button => button.Name),
                    Is.EquivalentTo(expected), when);
            });
        }

        async Task SetLayout(ScreenType layout)
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout.ToString()));
            await Client.WaitRunTicks(5);
        }

        try
        {
            foreach (var layout in Enum.GetValues<ScreenType>().Reverse())
            {
                await SetLayout(layout);
                await Check(all, $"{layout}: an admin");

                await Server.WaitPost(() => admins.DeAdmin(session));
                await RunTicksSync(30);
                await Check(Array.Empty<string>(), $"{layout}: after deadmin");

                // Away and back, so that the bar is a new one.
                await SetLayout(layout == ScreenType.Default ? ScreenType.Rack : ScreenType.Default);
                await SetLayout(layout);
                await Check(Array.Empty<string>(), $"{layout}: a new bar after deadmin");

                await Server.WaitPost(() => admins.ReAdmin(session));
                await RunTicksSync(30);
                await Check(all, $"{layout}: after readmin");
            }
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    [Test]
    public void StocksActionBarTakesAnotherColumnWhenItRunsOutOfHeight()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFDeckLayout.Down(4, 660f), Is.EqualTo((1, 4)));
            Assert.That(CFDeckLayout.Down(10, 660f), Is.EqualTo((1, 10)));
            Assert.That(CFDeckLayout.Down(11, 660f), Is.EqualTo((2, 10)));
            Assert.That(CFDeckLayout.Down(0, 10f), Is.EqualTo((1, 1)), "Always somewhere to drop an action.");
        });
    }

    /// <summary>
    /// The Rack's numbered hotbar is there with the Basic tab's words. Class and Spells have the number keys to
    /// themselves, with the key on each slot, in a grid of slots down to the bottom.
    /// </summary>
    [Test]
    public async Task TheRacksHotbarAndItsKeysFollowTheTab()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitPost(() =>
        {
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
            for (var i = 0; i < 12; i++)
                SEntMan.System<SharedActionsSystem>().AddAction(player, "CFLight");
        });
        await RunTicksSync(30);
        await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, nameof(ScreenType.Rack)));
        await Client.WaitRunTicks(5);
        try
        {
            await Client.WaitAssertion(() =>
            {
                var deck = ui.ActiveScreen!.GetWidget<CFGameHud>()!.Deck;
                var sections = deck.FindControl<BoxContainer>("Sections");
                deck.SelectTab(CFDeckTab.Common);
                Assert.That(sections.Visible, Is.True, "The hotbar is under the basic actions.");
                Assert.That(deck.TryKeyed(0, out _), Is.False, "The keys are the hotbar's.");

                deck.SelectTab(CFDeckTab.ClassFeatures);
                Assert.That(sections.Visible, Is.False);
                Assert.That(deck.TryKeyed(0, out _), Is.True);
                deck.SelectTab(CFDeckTab.Spells);
                Assert.That(sections.Visible, Is.False);
            });
            await Client.WaitRunTicks(30);
            await Client.WaitAssertion(() =>
            {
                var deck = ui.ActiveScreen!.GetWidget<CFGameHud>()!.Deck;
                var list = deck.FindControl<GridContainer>("List");
                var buttons = list.Children.OfType<ActionButton>().ToList();
                Assert.That(buttons, Has.Count.EqualTo(12));
                Assert.That(deck.TryKeyed(0, out var first), Is.True);
                Assert.That(first, Is.EqualTo(buttons[0].Action?.Owner), "1 is the first spell.");
                Assert.That(buttons.Select(button => button.Label.Text),
                    Is.EqualTo(new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "S1", "S2" }));

                var empty = list.Children.OfType<CFEmptySlot>().Count();
                Assert.That(empty, Is.GreaterThan(0));
                Assert.That((buttons.Count + empty) % list.Columns, Is.Zero, "Whole rows.");
                Assert.That(list.Children.Take(12), Is.All.InstanceOf<ActionButton>(), "The empty ones come last.");
                deck.SelectTab(CFDeckTab.Common);
            });
            await Client.WaitRunTicks(30);
            await Client.WaitAssertion(() =>
            {
                var hud = ui.ActiveScreen!.GetWidget<CFGameHud>()!;
                var hotbar = hud.Deck.FindControl<ActionsBar>("Bar").ActionsContainer;
                var holder = hud.Deck.FindControl<Control>("ListHolder");
                Assert.That(hotbar[0].Label.Text, Is.EqualTo("1"));
                Assert.That(hotbar[10].Label.Text, Is.EqualTo("S1"));
                Assert.That(hotbar.GlobalPosition.Y, Is.GreaterThanOrEqualTo(holder.GlobalPosition.Y + holder.Height), "Under the words.");
                Assert.That(hotbar.GlobalPosition.Y + hotbar.Height, Is.LessThanOrEqualTo(hud.Deck.GlobalPosition.Y + hud.Deck.Height));
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    /// <summary>Full View and Two Sides have a grid of slots on their tabs too.</summary>
    [Test]
    public async Task TheOtherSideBarsHaveTheGridToo()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitPost(() =>
        {
            var player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
            for (var i = 0; i < 3; i++)
                SEntMan.System<SharedActionsSystem>().AddAction(player, "CFLight");
        });
        await RunTicksSync(30);
        try
        {
            foreach (var layout in new[] { ScreenType.FullView, ScreenType.TwoSides })
            {
                await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout.ToString()));
                await Client.WaitRunTicks(5);
                await Client.WaitPost(() => ui.ActiveScreen!.GetWidget<CFGameHud>()!.Deck.SelectTab(CFDeckTab.Spells));
                await Client.WaitRunTicks(30);
                await Client.WaitAssertion(() =>
                {
                    var list = ui.ActiveScreen!.GetWidget<CFGameHud>()!.Deck.FindControl<GridContainer>("List");
                    Assert.That(list.Children.OfType<ActionButton>().Count(), Is.EqualTo(3), $"{layout}");
                    Assert.That(list.Children.OfType<CFEmptySlot>(), Is.Not.Empty, $"{layout}");
                    Assert.That(list.ChildCount % list.Columns, Is.Zero, $"{layout}: whole rows");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    /// <summary>What someone says is over their head, wherever on the screen the game view begins.</summary>
    [Test]
    public async Task SpeechBubblesAreOverTheSpeaker()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var eye = Client.ResolveDependency<IEyeManager>();
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        EntityUid player = default;
        await Server.WaitPost(() =>
        {
            player = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<Content.Shared.Mind.SharedMindSystem>()
                .ControlMob(Server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId, player);
        });
        await RunTicksSync(30);
        try
        {
            foreach (var layout in new[] { ScreenType.CarpFinder, ScreenType.Default, ScreenType.Rack, ScreenType.FullView, ScreenType.TwoSides })
            {
                await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, layout.ToString()));
                await Client.WaitRunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    var screen = ui.ActiveScreen!;
                    var message = new ChatMessage(ChatChannel.Local, "Hello", "[BubbleHeader]Me[/BubbleHeader][BubbleContent]Hello[/BubbleContent]", default, null);
                    var speaker = ToClientUid(player);
                    var root = new LayoutContainer();
                    screen.FindControl<LayoutContainer>("ViewportContainer").AddChild(root);
                    LayoutContainer.SetAnchorPreset(root, LayoutContainer.LayoutPreset.Wide);
                    root.AddChild(SpeechBubble.CreateSpeechBubble(SpeechBubble.SpeechType.Say, message, speaker));
                });
                await Client.WaitRunTicks(10);
                await Client.WaitAssertion(() =>
                {
                    var view = ui.ActiveScreen!.FindControl<LayoutContainer>("ViewportContainer");
                    var bubble = Descendants<SpeechBubble>(view).First();
                    var head = eye.WorldToScreen(CEntMan.System<SharedTransformSystem>().GetWorldPosition(ToClientUid(player)));
                    if (layout == ScreenType.Rack)
                        Assert.That(view.GlobalPixelPosition.X, Is.GreaterThan(100), "The bar is beside the view.");

                    Assert.That(bubble.GlobalPixelPosition.X + bubble.PixelWidth / 2f, Is.EqualTo(head.X).Within(3f), $"{layout}");
                    bubble.Parent!.Orphan();
                });
            }
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CCVars.UILayout, CCVars.UILayout.DefaultValue));
        }
    }

    private static void Inside(Control bar, string name)
    {
        var right = bar.GlobalPosition.X + bar.Width + 0.5f;
        foreach (var control in Shown(bar))
        {
            Assert.That(control.GlobalPosition.X + control.Width, Is.LessThanOrEqualTo(right),
                $"{name}: {control.GetType().Name} {control.Name} {(control as Label)?.Text} reaches past its bar.");
            Assert.That(control.Width + 0.5f, Is.GreaterThanOrEqualTo(control.DesiredSize.X - control.Margin.SumHorizontal),
                $"{name}: {control.GetType().Name} {control.Name} {(control as Label)?.Text} is squeezed.");
        }
    }

    /// <summary>What can be seen: not what a deck keeps on its other pages.</summary>
    private static IEnumerable<Control> Shown(Control control)
    {
        foreach (var child in control.Children)
        {
            if (!child.Visible)
                continue;

            yield return child;
            if (child is CFActionGrid or CFDeckSlotGrid)
                continue;

            foreach (var deeper in Shown(child))
                yield return deeper;
        }
    }

    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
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
