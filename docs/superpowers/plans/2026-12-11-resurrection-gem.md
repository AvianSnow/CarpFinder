# Resurrection Gem Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A 100 gp Resurrection Gem that raises a dead player when used on them or when its wearer would die, and a rank 5 Resurrect spell that conjures one for 75 gp.

**Architecture:** `CFDyingSystem` gains a way back from death and a cancellable event just before death. A server `CFResurrectionSystem` holds the rules (best trained skill, DC 12, the four degrees, asking the ghost, putting the mind back) and is called by the gem's 12 second do-after, by the worn gem's death hook, and by nothing else. The spell is an effect action whose effect raises a server event that takes the coins and spawns a gem.

**Tech Stack:** C# on RobustToolbox ECS, YAML prototypes, Fluent locale, NUnit integration tests on the meteor arena.

**Spec:** `docs/superpowers/specs/2026-12-11-resurrection-gem-design.md`

## Global Constraints

- CF code in `_CF/` folders, namespace `Content.*.CF.Resurrection`, classes prefixed `CF`, `[Dependency]` without `readonly`, classes `partial`, subscriptions by attribute.
- Price 100 gp is `CFItemPrice.copper: 10000`. The spell costs 7500 copper and needs level 8.
- DC 12, flat. Skills `Religion`, `Medicine`, `Society`; the roller must be trained in at least one and rolls the best modifier among the trained ones.
- Ritual 12 seconds. Conditions on a success: clumsy 1, drained 1, enfeebled 1 until the next long rest.
- Only a body with `CFPlayerCharacterComponent` can be raised.
- Tests load the arena through `CFDevMap`; build with `-c Tools`, run with `--no-build --filter`.

## Review Focus

- A ghost who took another body (a ghost role) or left the game: the ritual fails and the gem is kept.
- The gem moved out of the user's hand, or the target deleted, while the ghost is deciding: nothing is spent, nothing throws.
- A wearer who is killed outright (`Kill`, a fall into the void that deletes the body): the worn roll still happens for `Kill`; a deleted body is simply gone.
- A wearer with Diehard or doomed: the hook reads `DeathValue`, so it fires at their real death value.
- The spell cast with a full hand: the gem lands at the caster's feet, the coins are still spent once.

---

### Task 1: Back from death in `CFDyingSystem`

**Files:**
- Modify: `Content.Shared/_CF/Combat/CFDyingSystem.cs`
- Test: `Content.IntegrationTests/Tests/_CF/Combat/CFResurrectionTest.cs`

**Interfaces:**
- Produces: `public void Resurrect(EntityUid target, bool fullHp, EntityUid? healer = null)`: only acts on a dead `CFCombatant`; sets dying and wounded to 0, hit points to max or 1, clears stock trauma, forces Alive, raises `CFCombatantRevivedEvent`.
- Produces: `[ByRefEvent] public record struct CFAboutToDieEvent(EntityUid? Origin, bool Cancelled = false)`, raised on the target at the top of `Die`. When a handler sets `Cancelled`, `Die` returns at once and the handler has already set the creature's state.

- [ ] Test `ADeadCreatureComesBack`: kill a test hero with `Kill`, assert dead; `Resurrect(hero, false)` gives Alive, 1 hit point, dying 0; a second hero with `fullHp: true` has max hit points.
- [ ] Implement both, run the test.

### Task 2: The gem, the check and the ritual

**Files:**
- Create: `Content.Shared/_CF/Resurrection/CFResurrectionGemComponent.cs` (`dc = 12`, `ritualSeconds = 12`, `answerSeconds = 30`, plus `CFResurrectDoAfterEvent : SimpleDoAfterEvent` and `CFResurrectionSicknessComponent`)
- Create: `Content.Server/_CF/Resurrection/CFResurrectionSystem.cs`, `CFResurrectEui.cs`
- Create: `Content.Client/_CF/Resurrection/CFResurrectEui.cs` (stock `ReturnToBodyMenu`, sends `ReturnToBodyMessage`)
- Modify: `Content.Server/_CF/Character/CFLongRestSystem.cs` (ends the sickness)
- Create: `Resources/Prototypes/_CF/Entities/Objects/Magic/resurrection_gem.yml`, `Resources/Locale/en-US/_CF/resurrection.ftl`
- Modify: `Resources/Prototypes/_CF/Loadouts/cf_loadouts.yml` (`CFLoadoutResurrectionGem` in `CFGearBasics`)

**Interfaces:**
- Produces: `bool TryBestSkill(EntityUid user, out string skill, out int modifier)`; `bool CanRaise(EntityUid target)`; `CFDegree Apply(EntityUid gem, EntityUid roller, EntityUid target, int d20)` (the four results, deletes the gem when spent or shattered, returns the degree); `void EndSickness(EntityUid mob)`.
- The verb and `AfterInteractEvent` on the gem start the do-after; its end asks the ghost through `CFResurrectEui` when the player is not in the body, and `Apply` runs with a rolled d20 on agreement.

- [ ] Tests with fixed dice: critical success (full hit points, gem gone), success (1 hit point, clumsy, drained and enfeebled 1, gem gone, cleared by `LongRest`), failure (still dead, gem kept), critical failure (still dead, gem gone), untrained user (`TryBestSkill` false), a monster cannot be raised, the best trained skill is the one rolled, the gem costs 10000 copper and is in a loadout group.
- [ ] Implement, build, run.

### Task 3: The worn gem

**Files:**
- Modify: `Content.Server/_CF/Resurrection/CFResurrectionSystem.cs`

- [ ] Handle `CFAboutToDieEvent` on `CFCombatantComponent`: find a `CFResurrectionGem` in the `neck` slot, skip when the wearer is trained in none, roll, and on a success or critical success set `Cancelled` and bring the wearer to their feet as `Apply` does; on a critical failure delete the gem.
- [ ] Tests: `nextRoll` on the component fixes the die for tests. A wearer killed with a 20 stands with full hit points and no gem; with a 2 dies and the gem is gone; with a 5 (failure for the test hero) dies and keeps it; an untrained wearer dies and keeps it.

### Task 4: The Resurrect spell

**Files:**
- Create: `Resources/Prototypes/_CF/Spells/5/CFResurrect.yml`, entry in `Resources/Prototypes/_CF/Character/Spell/spells.yml`, text in `spells.ftl` as other spells have
- Modify: `Content.Shared/_CF/Effects/Types/CFUtilityEffects.cs` (`CFConjureGemEffect`: `prototype`, `copper = 7500`, `minLevel = 8`, raises `CFConjureGemRequestEvent`)
- Modify: `Content.Server/_CF/Resurrection/CFResurrectionSystem.cs` (answers it: level, `CFCoinSystem.TrySpend`, spawn to hand)

- [ ] Tests: a level 8 caster with 75 gp gets a gem and has 0 left; a level 7 caster gets none and keeps the coins; a level 8 caster with 74 gp gets none.
- [ ] Run `CFSpellSoundTest` and the spell catalog tests that walk every spell.

### Task 5: Docs

- [ ] Row in `.agent/Projectinstructions.md`, input rows in `.agent/codebase.md` and `Resources/ServerInfo/Guidebook/_CF/Actions.xml`, entry in `.agent/roadmap.md` with what was left out.
- [ ] Full `dotnet build -c Tools`, the new test class, and the neighbours it touches (`CFReactionTest`, `CFPhylacteryTest`).
