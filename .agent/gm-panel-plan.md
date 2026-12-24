# Game Master panel — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An in-game window for admins that answers retraining requests, gives XP and coins, shows any player's sheet, and edits a character's build for the round.

**Architecture:** A server `CFGameMasterSystem` holds every action as a plain method (tested directly). A server EUI (`CFGameMasterEui`, stock's admin-window pattern) checks the Admin flag on every message and calls the system. The client EUI opens a window laid out as Figma design A, reusing `CFCharacterSheetTab` on the real entity, which a PVS session override keeps in the GM's view.

**Tech Stack:** C# on RobustToolbox ECS; EUI (`Content.Server.EUI.BaseEui`, `Content.Client.Eui.BaseEui`); XAML UI; NUnit integration tests on the meteor arena (`CFDevMap`).

**Spec:** `.agent/gm-panel-design.md`. Mockup: https://www.figma.com/design/lZfnbtDBA6pzEquGpIgyiV (frame "A · Sidebar and tabs").

## Global Constraints

- Code in `_CF/GameMaster/` of each project; namespaces `Content.Server.CF.GameMaster`, `Content.Shared.CF.GameMaster`, `Content.Client.CF.GameMaster`; class names start with `CF`.
- `[Dependency]` fields without `readonly`, classes `partial`; handlers subscribe by attribute (`[SubscribeLocalEvent]`), never in `Initialize()`.
- Who may use it: sessions with `AdminFlags.Admin`, checked on the server for every message.
- Nothing is written to the database or the Phylactery. Every change lasts the round.
- Every give, approval, edit and spell grant is written to the admin log (`IAdminLogManager.Add(LogType.Action, ...)`) with GM, target and what changed.
- Window: `SetSize` 980×720, `MinSize` 760×520, `CFWindowFit.Fit(this)` from `Opened`; colours from the theme (`NanotrasenStylesheet.Theme` sheetlet or `CFHudPalette`), none hard-coded.
- Upstream edits only in the top bar (`GameTopMenuBar.xaml`, `GameTopMenuBarUIController.cs`), each marked `// CarpFinder: the GM panel`.
- Every text a player or GM reads is a locale key in `Resources/Locale/en-US/_CF/gamemaster.ftl`.
- No `List<T>` collection expressions, no `stackalloc` (client sandbox; `ss14rules.md`).
- Build: `dotnet build -c Tools -clp:ErrorsOnly -nologo`; tests: `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build --filter "FullyQualifiedName~CFGameMaster"`. A `Skipped` with "dirty-disposed" is a failure.

## Review Focus

1. The selected character is deleted, gibbed or its player leaves while the panel is open: the selection clears and nothing throws (Task 6 test).
2. Two GMs answer the same request: the second gets the "no such request" text and nothing changes twice (Task 2 test).
3. An edit is applied to a dying or dead character: refused with a reason, build untouched (Task 3 test).
4. A forged message names an entity that is not a player character (a training dummy) or a huge amount: ignored or capped (Task 6 test).
5. An ancestry change on a character holding a weapon and wearing a full bag: every item arrives on the new body, the player is in it, the old body is gone (Task 4 test).

---

### Task 1: Shared contract and rules

**Files:**
- Create: `Content.Shared/_CF/GameMaster/CFGameMasterEuiMessages.cs`
- Create: `Content.Shared/_CF/GameMaster/CFGameMasterRules.cs`
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterRulesTest.cs` (plain `[TestFixture]` class, not a `GameTest`: no game is needed)

**Interfaces:**
- Produces, all `[Serializable, NetSerializable]`:
  - `sealed class CFGameMasterEuiState(List<CFGmPlayerRow> Players, NetEntity? Selected, string? Notice) : EuiStateBase`
  - `sealed record CFGmPlayerRow(NetEntity Entity, string Name, string Player, string Ancestry, string Heritage, string Background, string Class, int Level, int Hp, int MaxHp, int TotalXp, int CarriedCopper, string? Party, CFGmRequest? Request)`
  - `sealed record CFGmRequest(int Number, int Level, CFLevelSlot Slot, string From, string To)`
  - messages, each `: EuiMessageBase`: `CFGmSelectMessage(NetEntity? Entity)`, `CFGmRefreshMessage()`, `CFGmResolveMessage(int Number, bool Approve)`, `CFGmGiveXpMessage(NetEntity Entity, int Amount, bool Party)`, `CFGmGiveCoinsMessage(NetEntity Entity, int Copper)`, `CFGmApplyBuildMessage(NetEntity Entity, CFCharacterBuildData Build, string Species)`, `CFGmGrantSpellMessage(NetEntity Entity, string Spell)`
  - `static class CFGameMasterRules`:
    - `const int MaxXpGift = 10000; const int MaxCopperGift = 100000;`
    - `static int ClampXp(int amount)` → 0 if ≤ 0, else min(amount, MaxXpGift); `static int ClampCopper(int copper)` likewise.
    - `static CFCharacterBuildData PrepareEdit(IPrototypeManager prototypes, CFCharacterBuildData current, CFCharacterBuildData edited, string oldAncestry, string newAncestry)`: returns a clone of `edited`; if `edited.Class != current.Class` it clears `LaterPicks`, class skill picks, the level 1 class feat, `Spells`, `ClassChoices` and the `OptionPicks` keyed by class options; if the heritage's `ancestries` does not hold `newAncestry` (and is not versatile) it clears `Heritage`.
    - `static int LevelsToRetake(int level)` → `Math.Max(0, level - 1)`.

- [ ] **Step 1: Write the failing tests** — `ClampsGiftsToTheirCaps` (`ClampXp(-5)==0`, `ClampXp(50)==50`, `ClampXp(999999)==10000`, `ClampCopper(999999)==100000`); `ChangingClassClearsTheClassPicks` (Fighter build with a level 1 class feat, a class skill and a level 2 pick → edited to Wizard: those are empty, `Background` kept); `KeepingTheClassKeepsLaterPicks`; `AHeritageOfAnotherAncestryIsCleared` (Human with `Skilled` heritage → Elf: `Heritage` empty; a versatile heritage is kept); `LevelsToRetakeIsLevelMinusOne` (`3 → 2`, `1 → 0`). Load prototypes the way other plain CF rules tests do (search `Tests/_CF` for a plain fixture using `IPrototypeManager`), or keep `PrepareEdit`'s prototype reads behind the heritage check only and pass a stub list of heritage ancestries.
- [ ] **Step 2: Run, expect FAIL** (types missing).
- [ ] **Step 3: Implement both files.** Find the exact field names for class skill picks and the class feat in `CFCharacterBuildData.cs`; which `OptionPicks` belong to the class are those whose key is a `cfClassChoice` or `cfFeat` of that class.
- [ ] **Step 4: Build, run, expect PASS.**
- [ ] **Step 5: Commit** — `git add` the three files; `git commit -m "Add GM panel messages and edit rules"`.

### Task 2: Server system — rows, giving, approvals

**Files:**
- Create: `Content.Server/_CF/GameMaster/CFGameMasterSystem.cs`
- Create: `Resources/Locale/en-US/_CF/gamemaster.ftl`
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterTest.cs` (`GameTest`, `Connected = false`, `CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 1))`, heroes built as `CFPhylacteryTest.Hero` does)

**Interfaces:**
- Consumes: Task 1 types; `CFExperienceSystem.GrantSoloXp(mob, amount, bypassModifiers: true)`, `AwardParty(string party, int amount)`, `ResolveRetraining(int, bool)`, `RequestChange(mob, level, slot, replacement)`; `CFPhylacterySystem.TotalXp(mob)`; `CFCoinSystem.Pay(mob, copper)`; `CFWalletSystem.Carried`/`CarriedCoins`; `CFPartySystem.PartyOf`.
- Produces on `CFGameMasterSystem`:
  - `List<CFGmPlayerRow> Rows()` — every entity with `CFPlayerCharacterComponent` and `CFExperienceComponent`, sorted by name.
  - `bool IsCharacter(EntityUid uid)`
  - `int GiveXp(EntityUid mob, int amount, bool party)` → characters that got it (0 if refused).
  - `bool GiveCoins(EntityUid mob, int copper)`
  - `string Resolve(int number, bool approve)`
  - `event Action? Changed` — raised after anything here or in Tasks 3–5 changes, and on `CFLevelUpRequestEvent` handled, request made (`CFRequestRetrainingEvent`), `PlayerSpawnCompleteEvent`, and `EntityTerminatingEvent` of a character (subscribe broadcast or by `CFPlayerCharacterComponent`; check no other system already subscribes that pair).

- [ ] **Step 1: Failing tests** — `RowsListEveryPlayerCharacterOnly` (two heroes and a `CFTrainingDummy` → 2 rows; a level 3 hero with 450 XP has `TotalXp == 2450`); `GiveXpToOneAndToTheParty` (solo: +100 on that hero only; party: both members of a `CFPartySystem.Join` party get it; amount 999999 gives 10000); `GiveCoinsPutsThemInTheWallet` (`CarriedCoins` rises by the copper given); `GiveToANonCharacterDoesNothing`; `ApprovingTwiceAppliesOnce` (make a request with `RequestChange`, `Resolve(n, true)` changes the skill; a second `Resolve(n, true)` returns the `cf-retrain-unknown` text and the build is unchanged).
- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement.** Gifts pass through `CFGameMasterRules.Clamp*`. Party XP uses the character's party name with `AwardParty`.
- [ ] **Step 4: Build, run, expect PASS.**
- [ ] **Step 5: Commit** — `"Add GM panel server actions: rows, gifts, approvals"`.

### Task 3: Editing a build (same ancestry)

**Files:**
- Modify: `Content.Server/_CF/GameMaster/CFGameMasterSystem.cs` (new partial file `CFGameMasterSystem.Edit.cs`)
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterEditTest.cs`

**Interfaces:**
- Consumes: `CFGameMasterRules.PrepareEdit`; `CFCharacterResetSystem.CanReset`, `ResetToLevelOne`; `CFExperienceSystem.AddXp`; `CFCharacterRequirements.Missing(prototypes, profile)`; `CFPhylacterySystem.TotalXp`.
- Produces: `enum CFGmEditResult { Applied, NotACharacter, CannotReset, Incomplete, BodySwapFailed }` and `CFGmEditResult TryApplyBuild(EntityUid mob, CFCharacterBuildData edited, string species, out EntityUid body)` — `body` is `mob`, or the new body after Task 4.

Order inside `TryApplyBuild`: refuse unless `IsCharacter` and `CanReset`; prepare with `PrepareEdit`; refuse if `Missing` of `DefaultWithSpecies(species).WithCFBuild(prepared)` is not empty; remember `TotalXp`; if `species` differs, hand over to Task 4's swap (until Task 4 lands, return `BodySwapFailed`); put `prepared` in `CFExperienceComponent.Build`; `ResetToLevelOne`; `AddXp(total)`; popup and chat line to the player (`cf-gm-edited`); raise `Changed`.

- [ ] **Step 1: Failing tests** — `AnEditKeepsTheTotalXp` (level 3 Fighter, 450 XP → background changed → level 1, `Xp == 2450`, `CanLevelUp(1)`); `AClassChangeClearsClassPicksAndApplies` (Fighter → Wizard with the Wizard's level 1 picks filled: class is Wizard, Fighter feat actions gone); `AnIncompleteClassChangeIsRefused` (Fighter → Wizard with no picks: `Incomplete`, still a Fighter); `ADyingCharacterIsNotEdited` (`CurrentHp = 0`, dying: `CannotReset`, build unchanged).
- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Build, run, expect PASS.**
- [ ] **Step 5: Commit** — `"GM panel: edit a build and keep total XP"`.

### Task 4: A new ancestry means a new body

**Files:**
- Create: `Content.Server/_CF/GameMaster/CFGameMasterSystem.Body.cs`
- Test: add to `CFGameMasterEditTest.cs`

**Interfaces:**
- Consumes: `StationSpawningSystem.SpawnPlayerMob(coords, job: null, profile, station: null)`; `CFCharacterSpawnSystem.ApplyBuild`; `MindSystem.TransferTo` (as `CFResurrectionSystem.cs:333` and `CFYellowMuskSystem.cs:178` do); `InventorySystem`, `SharedHandsSystem`; `CFPartySystem.Join`; `HumanoidCharacterProfile.DefaultWithSpecies`.
- Produces: `bool TrySwapBody(EntityUid old, string species, CFCharacterBuildData build, out EntityUid body)`, called from `TryApplyBuild`.

The new profile keeps the old name, age, sex and gender, takes `species` with that species' defaults for everything else (markings and colours are not carried over), and `build`. Spawn the body at the old body's coordinates; move every worn item slot by slot, then held items hand by hand; carry over the components a reset keeps (`CFCharacterResetSystem`'s `Kept` list) and `CFPlayerCharacterComponent`, `CFPlayerBodyComponent.User`, party membership; transfer the mind; delete the old body only once it is empty. On any failure before the mind moves, delete the new body and return false (`BodySwapFailed`); the old character is untouched.

- [ ] **Step 1: Failing tests** — `ANewAncestryGivesTheDefaultBodyAndKeepsEverything` (Human hero holding a longsword, wearing `CFAdventurersKit` with coins in the wallet, in a party, with a mind → Elf: `HumanoidProfileComponent.Species` is the Elf's, the sword is in a hand, the bag and wallet copper are on the new body, the mind's entity is the new body, the party is the same, the old entity is deleted, total XP kept); `AHeritageThatNoLongerFitsMustBePicked` (Human with a human heritage → Elf with no heritage picked: `Incomplete`, body unchanged).
- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Build, run, expect PASS.** Also start a client once (`dotnet run --project Content.Client -c Tools` against a local server) and swap a body by hand: sprite swaps are only fully checked by a real client.
- [ ] **Step 5: Commit** — `"GM panel: a new ancestry swaps the body"`.

### Task 5: Granting spells

**Files:**
- Create: `Content.Server/_CF/GameMaster/CFGameMasterSystem.Spells.cs`
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterSpellTest.cs`

**Interfaces:**
- Consumes: `CFCastingEntries.Main`, `CFSpellbookSystem.AddToRepertoire(mob, spell, entry, startPrepared: false)`; the at-will grant feats use (`CFGrantSpell`'s code path; call it, do not copy it).
- Produces: `bool GrantSpell(EntityUid mob, ProtoId<CFSpellPrototype> spell)`.

- [ ] **Step 1: Failing tests** — `ACasterLearnsItIntoTheMainEntry` (Wizard + Grease → in the main entry's repertoire); `ANonCasterGetsItAtWill` (Fighter + Light → the spell action exists and costs no slot); `AnUnknownSpellIsRefused`; `AnEditDropsGrantedSpells` (grant, then `TryApplyBuild` → spell gone, as the spec warns).
- [ ] **Step 2–4:** fail, implement, pass.
- [ ] **Step 5: Commit** — `"GM panel: grant spells"`.

### Task 6: Server EUI, command and permission

**Files:**
- Create: `Content.Server/_CF/GameMaster/CFGameMasterEui.cs`, `Content.Server/_CF/GameMaster/CFGameMasterCommand.cs`
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterEuiTest.cs` (`Connected = true`)

**Interfaces:**
- Consumes: Tasks 1–5; `EuiManager.OpenEui(eui, session)`; `IAdminManager.HasAdminFlag(session, AdminFlags.Admin)` and `OnPermsChanged`; `PvsOverrideSystem.AddSessionOverride(uid, session)` / `RemoveSessionOverride`.
- Produces: `CFGameMasterEui` (server, `BaseEui`): `GetNewState()` builds `CFGameMasterEuiState` from `Rows()`; `HandleMessage` returns at once unless the session has `AdminFlags.Admin` (and closes the EUI if it lost it); each action message resolves the `NetEntity`, requires `IsCharacter`, calls the system, writes the admin log, stores the result text as `Notice`, and `StateDirty()`. Selecting moves the PVS override; `Closed()` removes it and unsubscribes `Changed`. A selected entity that terminates clears the selection.
- `[AdminCommand(AdminFlags.Admin)] CFGameMasterCommand : LocalizedEntityCommands`, `Command => "gmpanel"`, opens one EUI per session (a second call focuses the open one).

- [ ] **Step 1: Failing tests** — `ANonAdminIsIgnored` (`DeAdmin` the pair's session; send `CFGmGiveXpMessage` through `HandleMessage`: no XP); `AnAdminGivesThroughThePanel` (admin session, same message: XP given, `Notice` set); `SelectingKeepsTheCharacterInView` (after `CFGmSelectMessage` the session has an override for that entity; after `Close` it does not — check through `PvsOverrideSystem`'s public queries or by the entity reaching the client); `ADeletedSelectionClears` (select, delete the hero, tick: state `Selected == null`, no exception); `AForgedTargetIsIgnored` (message naming a `CFTrainingDummy`: nothing happens).
- [ ] **Step 2–4:** fail, implement, pass.
- [ ] **Step 5: Commit** — `"GM panel: server window and gmpanel command"`.

### Task 7: Client window — button, sidebar, Sheet, Give, Approvals

**Files:**
- Create: `Content.Client/_CF/GameMaster/CFGameMasterEui.cs`, `CFGameMasterWindow.xaml(.cs)`, `CFGmPlayerRowControl.xaml(.cs)`, `CFGmGiveTab.xaml(.cs)`, `CFGmApprovalsView.xaml(.cs)`, `CFGameMasterUIController.cs`
- Modify: `Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml` (a `CFGameMasterButton` beside `CFPartyButton`), `GameTopMenuBarUIController.cs` (Load/Unload like `_cfParty`), `Content.Client/_CF/Character/CFCharacterSheetTab.xaml.cs` (add `public bool ReadOnly`; `BindRoll` does nothing while it is set)
- Test: `Content.IntegrationTests/Tests/_CF/GameMaster/CFGameMasterWindowTest.cs`

**Interfaces:**
- Consumes: Task 1 state and messages; `CFCharacterSheetTab.Update(EntityUid)`; `IClientAdminManager.AdminStatusUpdated` and `HasFlag(AdminFlags.Admin)` for the button's visibility (as `AdminUIController.AdminStatusUpdated` does).
- Produces: `CFGameMasterWindow` with `event Action<NetEntity?> OnSelect`, `OnResolve(int, bool)`, `OnGiveXp(NetEntity, int, bool)`, `OnGiveCoins(NetEntity, int)`, `OnRefresh`; `void SetState(CFGameMasterEuiState state, IEntityManager entities)`. The button runs `gmpanel`.

Layout as Figma frame A: title bar; left sidebar 250 wide (Approvals entry with a count badge, search, rows: name, "Ancestry Class · Ln", HP bar, request badge, Refresh button); right: header (name, "Ancestry (Heritage) · Background · Class · Level N", "Player · Party · HP", +XP and +Gold opening the Give tab), tabs Sheet, Edit build, Spells, Give (Edit and Spells are empty placeholders until Task 8), Notice line. Sheet tab holds a `CFCharacterSheetTab` with `ReadOnly = true`, updated when the selected entity exists on the client. Give tab: XP field with Minor/Moderate/Major buttons (values from `CFExperienceAwards.TryAccomplishment`), "this character / whole party" choice, coins as pp/gp/sp/cp fields. Approvals: rows oldest first, with From → To, View sheet, Decline, Approve.

- [ ] **Step 1: Failing tests** — `TheWindowFitsSmallScreens` (lay it out at 1280×800 and 1024×640 with six sample rows and a selected sheet; `CFSmallScreenTest.FindOutside` finds nothing); `AReadOnlySheetDoesNotRoll` (clicking a skill on a `ReadOnly` sheet sends no roll event); `TheButtonIsForAdminsOnly` (non-admin client: `CFGameMasterButton.Visible` false).
- [ ] **Step 2–4:** fail, implement, pass. Start a real client once and open the panel (sandbox checks only run there).
- [ ] **Step 5: Commit** — `"GM panel: client window with sheet, gifts and approvals"`.

### Task 8: Client Edit build and Spells tabs, and docs

**Files:**
- Create: `Content.Client/_CF/Lobby/UI/CharacterBuilder/CFBuilderEntries.cs`; `Content.Client/_CF/GameMaster/CFGmEditTab.xaml(.cs)`, `CFGmSpellsTab.xaml(.cs)`
- Modify: `Content.Client/_CF/Lobby/UI/HumanoidProfileEditor.Builder.cs` (use `CFBuilderEntries`, behaviour unchanged); `.agent/codebase.md`, `.agent/Projectinstructions.md`, `.agent/roadmap.md`
- Test: add to `CFGameMasterWindowTest.cs`; rerun `CFSmallScreenTest` and `CFLobbyTest`

**Interfaces:**
- Produces: `static class CFBuilderEntries` with `List<Pf2eListEntry> Ancestries(IPrototypeManager)`, `Heritages(IPrototypeManager, string ancestry)`, `Backgrounds(IPrototypeManager)`, `Classes(IPrototypeManager)`, `ClassChoices(IPrototypeManager, string cls, string slot)` — moved out of the editor's picker methods (the `SelectionView.Show` calls in `HumanoidProfileEditor.Builder.cs`), not rewritten.
- Consumes: `Pf2eSelectionView`, `BoostAssignmentView`, `SkillAssignmentView`, `SpellSelectionPopup`; `CFCharacterRequirements.Missing`; `CFGameMasterRules.PrepareEdit`, `LevelsToRetake`; messages `CFGmApplyBuildMessage`, `CFGmGrantSpellMessage`.

Edit tab: starts from the selected entity's `CFExperienceComponent.Build` (networked) and species; buttons for Ancestry, Heritage, Background, Class and each class choice slot open `Pf2eSelectionView` with `CFBuilderEntries`; after a class change, the class's level 1 picks (boosts, class skills, class feat, spells) are asked with the same views. Below: the preview line `cf-gm-edit-preview` ("{name} goes back to level 1 as a {class}. {gender} keeps {xp} XP and takes levels 2 to {level} again on the Level Up tab. Gear and coins stay."; no level part when `LevelsToRetake` is 0), and a warning that GM-granted spells go. Apply is disabled while `Missing` is not empty. Spells tab: each casting entry's known and prepared spells, and a search over `cfSpell` with Grant.

- [ ] **Step 1: Failing tests** — `ApplyIsDisabledUntilTheBuildIsComplete` (set class to Wizard on a Fighter's build: Apply disabled; fill picks: enabled); `ThePreviewNamesTheLevelsToRetake` (level 3 → text holds "levels 2 to 3"); `TheLobbyListsAreUnchanged` (for each list, `CFBuilderEntries` gives the same ids, in order, as before the move: compare against a list captured in the test from prototypes the way the editor filtered them).
- [ ] **Step 2–4:** fail, implement, pass. Run `CFSmallScreenTest` and `CFLobbyTest`: still pass.
- [ ] **Step 5: Docs.** `codebase.md`: a row in "Input" (top bar GM button / `gmpanel`), the GameMaster folder in Server/Client lines, the top bar edit in "Upstream files CF has edited". `Projectinstructions.md`: a row "Changing a character from outside its own build (GM)" → `CFGameMasterSystem` (`GiveXp`, `GiveCoins`, `TryApplyBuild`, `GrantSpell`). `roadmap.md`: tick or add the GM panel item with build, test and round results.
- [ ] **Step 6: Full check.** `dotnet build -c Tools` (errors only), all `CFGameMaster` tests, a Release build (`dotnet build -c Release -clp:ErrorsOnly`), and a local round of at least 3 minutes with the panel used on a second character.
- [ ] **Step 7: Commit** — `"GM panel: edit build and spells tabs, docs"`.
