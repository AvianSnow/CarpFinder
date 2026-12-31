# Lobby / HumanoidProfileEditor CF overlay

How CarpFinder replaces the stock character editor without rewriting upstream Lobby files.

## Goal

- `Content.Client/Lobby/**` stays identical to SS14 upstream (merge-friendly).
- CF character builder UI + logic lives under `Content.Client/_CF/Lobby/UI/`.
- Runtime type remains `Content.Client.Lobby.UI.HumanoidProfileEditor` so `LobbyUIController` / `CharacterSetupGui` need no edits.

## Layout

```
Content.Client/Lobby/UI/HumanoidProfileEditor.*     # stock upstream (on disk, not compiled)
Content.Client/_CF/Lobby/UI/
  HumanoidProfileEditor.xaml(+.cs, Appearance, BasicInfo, Builder, FlavorText, Roles, Traits)
  CharacterBuilder/   # Weapons/Defense/Gear/Spells tabs, SpellSelectionPopup, Pf2eSelectionView, …
```

Stock partials that still match CF controls can stay compiled from Lobby if desired (`Markings.cs`, `Exports.cs`, `Sheetlet.cs`). Overridden partials are `Compile Remove`d in the csproj.

## Content.Client.csproj wiring

```xml
<!-- Exclude stock editor sources -->
<Compile Remove="Lobby\UI\HumanoidProfileEditor.xaml.cs" />
<Compile Remove="Lobby\UI\HumanoidProfileEditor.Appearance.cs" />
<!-- … BasicInfo, FlavorText, Roles, Traits … -->

<!-- AFTER XamlIL.targets import (it Includes **\*.xaml) -->
<EmbeddedResource Remove="Lobby\UI\HumanoidProfileEditor.xaml" />
<AdditionalFiles Remove="Lobby\UI\HumanoidProfileEditor.xaml" />
```

`AdditionalFiles Remove` is required: the name generator errors on multiple `HumanoidProfileEditor.xaml` files even if EmbeddedResource alone is removed.

## x:Class is mandatory under `_CF/`

Without `x:Class`, XamlIL uses the embedded resource path as the type name:

- Path `_CF/Lobby/UI/Foo.xaml` → looks for `Content.Client._CF.Lobby.UI.Foo`
- Real namespace is `Content.Client.CF…` or `Content.Client.Lobby.UI…` → **compile miss** → runtime `No precompiled XAML found for …`

Always set:

```xml
x:Class="Content.Client.Lobby.UI.HumanoidProfileEditor"
```

and for builder controls:

```xml
x:Class="Content.Client.CF.Lobby.UI.CharacterBuilder.WeaponsTab"
```

(etc. for Defense/Gear/Spells/Pf2eSelectionView)

## CharacterBuilder namespace

```csharp
namespace Content.Client.CF.Lobby.UI.CharacterBuilder;
```

Referenced from the editor XAML as:

```xml
xmlns:builder="clr-namespace:Content.Client.CF.Lobby.UI.CharacterBuilder"
```

## Character window overlay

Same pattern for the in-game character menu (`C`):

- Stock: `Content.Client/UserInterface/Systems/Character/CharacterWindow.*` + `CharacterUIController.cs` (Compile/EmbeddedResource/AdditionalFiles Remove)
- CF: `Content.Client/_CF/UserInterface/Systems/Character/` — Pathfinder sheet tab, Spells tab, Shop tab, stock Info tab
- `CFSpellsTab` lists the spells granted as actions, grouped by rank, with Cast. Prepared classes (`cfClass` `spellcasting.prepared: true`) get a Spell Preparation window: search, Add, or drag a spell onto a slot of the same rank. It edits the plan the server applies at the next long rest. Spontaneous casters cast from Known Spells and do not see that button. Rituals and Activations are the known spells whose traits are Ritual or Focus.
- The window opens at 980 by 720, can be resized down to 760 by 520, and shrinks to a screen smaller than it (`CFWindowFit`). `CFSmallScreenSheetTest` checks every tab at 1280 by 800 and 1024 by 640.
- Sheet controls: `Content.Client/_CF/Character/` (`CFCharacterSheetTab`, `CFSheetSkillRow`) with `x:Class="Content.Client.CF.Character.…"`. The shop's view and window are in `Content.Client/_CF/Shop/` (`CFShopView`, `CFShopWindow`, `Content.Client.CF.Shop`)
- `CFShopView` is the shop body. The character menu embeds it as a tab. `CFShopWindow` hosts the same view when a merchant opens a popup.
- The shop lists non-abstract `CF*` entity prototypes that have `Item`. The footer shows the coins in the player's wallet as pp / gp / sp / cp (10 of a coin rolls into the next). Accept sends `CFShopPurchaseEvent` only when the wallet covers the cart. The server spends coins from the wallet and puts each item in an empty hand, then the backpack (`back` storage), then on the ground around the player, or on a guild buy pallet when the merchant stands beside one. Unpriced items cannot be bought.

## Options menu overlay

Starlight's options menu (9 December 2026), the same way:

- Stock: `Content.Client/Options/UI/OptionsMenu.*`, `OptionSlider.*`, `OptionDropDown.*`, `Tabs/MiscTab.*`, `Tabs/AccessibilityTab.*` are swapped out whole (Compile, EmbeddedResource and AdditionalFiles Remove). `Tabs/GraphicsTab.xaml`, `AudioTab.xaml` and `AdminOptionsTab.xaml` are swapped out as XAML only: their stock code-behind still compiles, against the control names our XAML generates, so keep every `Name` when editing them.
- CF: `Content.Client/_CF/Options/UI/`, each with `x:Class` set to the stock type. `OptionsMenu` is a `CFSectionNav` sidebar (`Sections`, which `OptionsUIController` uses to open a tab). `Tabs/CFInterfaceTab` is new: theme, accents, classic styling, UI scale, HUD theme and layout, chat opacity, separated chat width.
- `KeyRebindTab` stays stock, because it carries a marked edit. UI scale moved from Graphics to the Interface tab (31 December 2026), so its block in `GraphicsTab.xaml.cs` is commented out in a marked edit. Show airship hulls (`graphics.ship_hulls`) is another marked line there. On Automatic, `CFSmallScreenScale` (`Content.Client/_CF/UserInterface/`) makes the main window 75% when it is lower than 900 pixels, by moving the engine's autoscale cutoffs. How the game view is scaled stays on Graphics, under Game view.

## Lobby overlay and the character setup window

Starlight's lobby layout (9 December 2026), the same way:

- Stock: `Content.Client/Lobby/UI/LobbyGui.*` and `LobbyCharacterPreviewPanel.*` are swapped out whole. CF: `Content.Client/_CF/Lobby/UI/LobbyGui.xaml(.cs)` and `LobbyCharacterPreviewPanel.xaml(.cs)`, with `x:Class` set to the stock types and every member `LobbyState`, `LobbyUIController` and `AHelpUIController` read kept by name. Add a new one there, never a renamed one.
- Layout: a top bar (`LobbyTopBar`), the character card and server info on the left (`LobbyCard`), votes in the middle, and the chat column on the right, dragged wider by `CFResizeHandle` (`ui.lobby_chat_width`) and folded with its header (`ui.lobby_chat_collapsed`). `RightSide` is a plain `Control`: only the chat's own `ChatPanel` is drawn behind the chat, so its opacity shows the lobby art. The ready panel is `HubPanel`.
- `CFFlatLobbySheetlet` draws the cards, bar and ready panel in the theme's background at `ui.lobby_opacity` (Interface tab, Lobby card); changing it rebuilds the sheet.
- The character card shows the sprite, name, ancestry, class and level: `SetProfile`, called from a marked line in `LobbyUIController.RefreshLobbyPreview`.
- Customize opens a window, never a second lobby screen: `LobbyGui.SwitchState(CharacterSetup)` calls `LobbyUIController.OpenCharacterSetupWindow` (`Content.Client/_CF/Lobby/LobbyUIController.CF.cs`). There is one `CharacterSetupGui`, built the first time it is opened and not as the lobby opens (`RefreshLobby`; building it froze old laptops on every join): after that it waits in the hidden `CharacterSetupState` and moves into `CFCharacterSetupWindow` while that is open. Closing with unsaved changes asks first (`RequestCloseCharacterSetup`, stock's save panel); `CloseCharacterSetupWindow` shuts it without asking. A maximize button fills the screen and is remembered (`ui.character_setup_maximized`). The pop out button beside it moves the editor into a real desktop window (`CFPopOutWindow`, 9 December 2026): the same `CharacterSetupGui` moves over, its own header bar shows again as the desktop window has no title bar of ours, and closing that window, or `CloseCharacterSetupWindow`, brings the gui back to the lobby. The save question still opens in the game window.
- Small screens (9 December 2026, after a Steam Deck player had pickers cut off at 1280 by 800): on a screen the 1200 by 720 window does not fit with 100 pixels to spare, it opens filling the screen, without remembering that. The character list (230 wide, with Rules, Stats and Admin Remarks stacked under it) hides and shows with the Characters button in the editor's header (`LobbyUIController.ShowCharacterList`, `ui.character_list_shown`), and picking a character hides it. `CFSmallScreenTest` lays every tab and picker out for every premade hero at 1280 by 800 with the list, and at 1024 by 640 (the Deck at 125% UI scale) without, and fails on anything past the window's edge: run it after changing the editor's layout.
- Marked edits: `CharacterSetupGui.xaml(.cs)` (no grey box, a `CharacterList` column and `CharacterListDivider` that can be hidden, a public `HeaderBar` the window hides, Stats, Remarks and Rules under the character list), `LobbyUIController.cs` (the window opens and shuts with the editor, the card gets the profile), `LobbyState.cs` (the server's right panel width no longer sizes the chat).

## The editor's Appearance and Body tabs

Starlight's Body tab, ported on 9 December 2026 into `Content.Client/_CF/Lobby/UI/Body/` as `CFBodyTab`, `CFBodyPreviewControl`, `CFBodyPartPreviewControl`, `CFMarkingCard`, `CFBodySpritePicker` and `CFVirtualGridContainer`, styled by `CFFlatCharacterEditorSheetlet`. The editor's partial `HumanoidProfileEditor.Body.cs` builds it, the Body Sprite section and the size rows. Tab 0 is Appearance and tab 1 Body; the PF2e tabs follow and only show after Accept. The preview in the header hides while Body is open, and the dummy is loaded without clothes for that tab (`SetPreviewEntity`). A colour is edited with `CFColorPicker` (Starlight's picker, `Content.Client/_CF/UserInterface/ColorPicker/`): a square, a hue bar, RGB, HSV, HSL or grey sliders, a hex box and a grid of 32 saved colours. A colour's `Constrain` goes to the picker, which darkens what is not allowed. Skin tones on a tone scale keep their one slider. Glowing markings are left out.

## The Appearance tab's body

While the Appearance tab is open, the header's preview (the body, the rotate arrows and Show clothes) moves into a panel beside its fields and is drawn at scale 7, as large as the Body tab draws its body; the header's preview panel hides meanwhile. Any other tab puts it back in the header at scale 3 (`HumanoidProfileEditor.Preview.cs`, `RefreshPreviewPlace`). `CFLobbyTest.TheAppearanceTabShowsTheBodyLarge` checks it.

## The expand button

A button left of the editor's tab row (`ExpandTabsButton`, `HumanoidProfileEditor.Expand.cs`, 10 December 2026) makes the tabs fill the window: it hides the editor's header, the ABCJ panel and the character list, and pressed again brings them back, the list as `ui.character_list_shown` has it. Save, Reset and ••• move to the right end of the tab row meanwhile (`ExpandedActions`, laid over the tab row). It is not remembered. While it is on, the Body button's wide view leaving does not bring the ABCJ panel back: `RefreshSummaryPanel` asks both. The lobby hides the list through `TabsExpandedChanged`. `CFLobbyTest.TheExpandButtonGivesTheTabsTheWholeWindow` checks it.

## Verify

```bash
dotnet build Content.Client/Content.Client.csproj -t:Rebuild --no-restore 2>&1 \
  | grep -E 'XAMLIL|Unable to find|Build succeeded|Build FAILED'
```

Expect `Build succeeded` and **no** `Unable to find type 'Content.Client._CF…'` lines.
