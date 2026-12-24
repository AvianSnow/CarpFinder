# Game Master panel — design

Date: 24 December 2026. Mockups: Figma file "CarpFinder GM Panel concepts" (https://www.figma.com/design/lZfnbtDBA6pzEquGpIgyiV), design **A · Sidebar and tabs** chosen.

## Why

A game master today runs the session from the console: `cfretrain` to list and answer retraining requests, `givexp` to give a party XP. Nothing gives one player XP or coins, nothing shows a player's sheet to the GM, and nothing changes a character's build mid-round. The panel puts all of that in one window, so a GM can run a session without stopping to type.

## Goals

- Answer retraining requests with Approve and Decline buttons, and see a request beside the sheet it changes.
- Give XP and coins to one player or to their party.
- See any player character's sheet as the player sees it (the character window's Pathfinder sheet), from anywhere on the server.
- Edit a character's build: ancestry, heritage, background, class (and its subclass choices), attribute boosts, skills, feats; and grant spells.

## Non-goals

- Nothing persists past the round. The saved profile in the database and the Phylactery vaults are not read or written.
- No new GM role: whoever has `AdminFlags.Admin` (the people who can run `cfretrain` and `givexp` today) is a GM.
- The console commands stay; the panel calls the same server code.
- Not a replacement for VV or stock admin tools (teleporting, healing, smiting).

## Anti-goals

- A client can never cause a change by itself: every message is checked on the server for the Admin flag and re-validated, as `cfretrain` approvals are today.
- An edit must never leave a broken half-build (picks of the wrong class, actions of a feat no longer held). That is why class changes reset (below).
- The panel must not push the GM over the game state size limit (`ss14rules.md`, "Game states have a size limit").

## Constraints

- CF code under `_CF/`, `CF` prefixes, attribute subscriptions, no upstream edits beyond the marked top bar lines (the button in `GameTopMenuBar.xaml`, its load and unload in `GameTopMenuBarUIController.cs`, as the party button has), per `Projectinstructions.md`.
- Window fits a Steam Deck: `SetSize` 980×720, `MinSize` at most 760×520, `CFWindowFit.Fit(this)` on open (`CFSmallScreenTest`).
- Colours from the theme (Hearthwood is the default), never hard-coded frames.

## Approaches considered

1. **A window of its own, opened from a GM button on the top bar shown to admins only, and a `gmpanel` command** (chosen). Built as an EUI, like stock's admin windows, so it works while the GM is an aghost and the server owns the session and checks permission per message. Most work, one marked line in upstream.
2. **A tab in the stock admin menu (F7).** GMs already know it, but it is an upstream file (merge conflicts) and too narrow for a sheet.
3. **Right-click verbs on a character.** Cheap, but only reaches characters on screen, and approvals have no character to click.

Layout: of three mockups (A sidebar and tabs, B queue first, C one table), the user chose A.

## What the GM sees (design A)

A 980×720 window titled "Game Master".

- **Left sidebar (250 wide):** an **Approvals** entry with a count badge; a search box; the player characters in the round, each with name, ancestry, class, level, an HP bar, and a badge when they have a request waiting. The selected one is outlined in the accent colour.
- **Right side:** a header with a portrait box, name, "Ancestry (Heritage) · Background · Class (subclass) · Level N", and "Player: ckey · Party: name · HP x / y"; quick **+XP** and **+Gold** buttons. Below it, tabs:
  - **Sheet** — read only: abilities, defenses, XP bar, coins carried, skills, feats and spells. This is `CFCharacterSheetTab` itself, not a copy.
  - **Edit build** — drop-downs for ancestry, heritage, background, class and the class's subclass slots; attribute boosts; skills; level 1 feats. Apply shows what will happen first (see Editing).
  - **Spells** — the character's known and prepared spells per casting entry, and a searchable list to grant one.
  - **Give** — XP (a number, or the award buttons Minor, Moderate, Major as in `givexp`) and coins (pp/gp/sp/cp), to this character or to their whole party.
- **Approvals view** (clicking the sidebar entry): the pending requests, oldest first: who, what slot, from → to, with View sheet, Decline, Approve. The selected player's header also shows their pending request with the same two buttons.
- Footer of the Sheet tab: "Read-only view" and an **Edit build** button.

The mockup also showed **Conditions** and **Teleport to**. Those were my additions, not asked for; they are out of scope for the first version (see Left to the builder).

## Behaviour

### Who and how it opens

- The top bar button and the `gmpanel` command appear and work only for sessions with `AdminFlags.Admin`. The server opens the EUI; a message from a session that lost the flag closes it.
- One panel per GM. Several GMs can have it open at once.

### Seeing a sheet from afar

The sheet tab reads components on the client. While a character is selected, the server adds a PVS session override for it to the GM's session (`PvsOverrideSystem.AddSessionOverride`) and removes it when another is selected or the panel closes. The client then calls `CFCharacterSheetTab.Update(entity)` on the real entity, so the sheet is the player's own, with no second copy to keep in step. The player list itself (names, class, level, HP, XP, coins, request flag) comes in the EUI state, which the server sends when the panel opens and when something in it changes, never on a timer. "Something" is: a player character spawning or leaving, a level taken, a retraining request made or answered, and any action the panel itself performs. Coins in the list are `CFWalletSystem.Carried` (wallet, hands, bags), worked out when the state is built; the list is not resent for every coin that moves, and a Refresh button in the sidebar rebuilds it. *(Builder-check call: watching every container change on every player for a number in a list is not worth it.)*

### Approvals

Each character holds at most one request at a time (`CFExperienceComponent.Retraining` is a single value; `RequestChange` refuses a second), so the Approvals view is the characters with a request, sorted by request number (oldest first). Approve and Decline call `CFExperienceSystem.ResolveRetraining(number, approve)`, which already re-checks the request. The result text shows in the panel. Requests are listed from `CFExperienceComponent.Retraining`; the EUI state carries the number, character, level, slot, from and to, so the panel can lay them out (not the preformatted line `PendingRetraining` returns today).

### Giving

- XP to one character: `CFExperienceSystem.GrantSoloXp(mob, amount, bypassModifiers: true)`. To the party: `AwardParty(party, amount)`. The amount is positive and capped (a sanity cap the builder picks).
- Coins: `CFCoinSystem.Pay(mob, copper)`, which spawns coins into the wallet, then the bag, then the floor.
- Every give is logged to the admin log with the GM, target and amount.

### Editing the build

Every build edit is made on a copy of the character's build (`CFExperienceComponent.Build`), validated with the same rules the server uses for a profile from a client (`CFCharacterRequirements`, `CFClassChoices`, `CFOptionChoices`, `CFSkills`, `CFSpellSlots.Allowed`), and applied by sending the character back to level 1 on that build:

1. `CFCharacterResetSystem.CanReset(mob)` must hold (alive, not dying), or the panel says why.
2. Remember the character's **total** XP: `(level − 1) × 1000 + Xp`, as `CFPhylacteryRules.TotalXp` works it out. `CFExperienceComponent.Xp` alone is only the progress toward the next level (`TryLevelUp` takes 1000 off per level), so remembering it would lose levels.
3. Put the edited build in place and call `ResetToLevelOne(mob)`.
4. Give the total back with `AddXp` (the reset sets XP to 0; `AddXp` has no cap). The player then takes each level again, one by one, on the Level Up tab.
5. Tell the player in a popup and in chat what the GM changed.

What happens to the picks in the build:
- **Class changed:** every later-level pick is cleared, and so are the level 1 picks that belong to the class: class skill picks, the level 1 class feat, spells, and the `OptionPicks` of class choices. The Edit tab then asks for them, the way the lobby builder does for a new character, and Apply stays disabled until `CFCharacterRequirements` and the class's choices are met. *(Builder-check call: clearing is cleaner than letting validation silently drop them.)*
- **Anything else changed:** later picks stay, and `CFSkills.DropUnqualifiedFeats` and the level-up validation drop the ones that no longer fit, exactly as they would for a saved character.

Before Apply, the panel shows how many levels must be taken again: "Mira goes back to level 1 as a Sorcerer. She keeps her 2,450 XP and takes levels 2 and 3 again on her Level Up tab. Gear and coins stay."

### Granting spells

A granted spell is a GM gift outside the build, so it survives later level-ups:
- To a character with a casting entry: added to the main entry's repertoire (`CFSpellbookSystem.AddToRepertoire`); a prepared caster can then prepare it, a spontaneous caster casts it from slots.
- To a character with no casting entry: granted as an innate at-will spell action, as a feat-granted spell is today.
- A reset (an Edit build apply) keeps no GM gifts; the panel warns about this.

## Left to the builder

- EUI message and state shapes, and how state is kept small (a list of a few dozen rows; the sheet itself is not in it).
- The XP cap, and how coins are typed.
- Search and sort order of the sidebar.
- Tests: a server test per action (approve, decline, give XP solo and party, give coins, edit with reset keeps XP, class change clears later picks, non-admin message rejected), and a client layout test at 1280×800 and 1024×640.
- Conditions and Teleport to are later work; leave the tab row able to take more tabs.

### Changing ancestry (decided by the user, 24 December 2026)

The build stores no ancestry: it is read from the body's species (`CFCharacterBuildData.cs:11`, `HumanoidProfileComponent.Species`), and `ResetToLevelOne` rebuilds from that species. **A new ancestry means a new body:** the character's species is changed to the new ancestry's default humanoid body (as picking another ancestry in the lobby does), then the reset runs on it. Markings and colours that the new body cannot take are dropped; the name, age, sex and gear stay. A heritage that does not fit the new ancestry is cleared and the Edit tab asks for one. Rejected: keeping the body and adding a separate ancestry field, which every `FindAncestry(profile.Species)` caller would have to learn to read.
