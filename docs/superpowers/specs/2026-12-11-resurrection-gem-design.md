# Resurrection Gem

## Intent

Death is final today: at dying 4 a player can only respawn as a new life. The Resurrection Gem gives a party a
costly way to bring a dead player back, by the rules of the Resurrect ritual (Player Core p. 394), and keeps
Resurrect in the magic system for when characters reach high level.

## Goals

- An item, the Resurrection Gem, sold in the shop for 100 gp, worn on the neck or held in a hand.
- Held: any player uses it on a dead player to resurrect them.
- Worn: when its wearer would die, it rolls for them and brings them back before death.
- Resurrect exists as a rank 5 spell with the `Ritual` trait. A character of level 8 or higher who has it casts
  it to conjure a gem into their hand for 75 gp of carried coins.

## Non-goals

- Monsters, companions and other creatures that are not player characters cannot be resurrected.
- No way to learn Resurrect yet: the level cap is 5 and spells stop at rank 3.
- The heightened versions (no body needed, higher level targets).
- Secondary casters. One player does it alone.

## Anti-goals

- A resurrection that duplicates a player (a ghost who has respawned must never also be raised).
- A gem that is usually lost to a bad roll.

## Our changes from the ritual

| Ritual | Here |
|---|---|
| Gems worth 75 gp x the target's level | The gem itself, 100 gp. Conjured by the spell for 75 gp |
| Religion at expert, two helpers roll Medicine and Society | One player, one roll, with the best of Religion, Medicine and Society they are trained in. At least one must be trained |
| DC by rank | Flat DC 12 (the user's choice, 11 December 2026) |
| 1 day | A 12 second ritual |
| Target up to level 10, dead within a year | Any dead player character whose body still exists |
| Conditions for a week that cannot be removed | Clumsy 1, drained 1 and enfeebled 1 until the next long rest (builder's call) |

## Rules

**Held.** Using the gem on a dead player character starts a 12 second ritual (a do-after; moving away or
dropping the gem breaks it and nothing is spent). The target's player must still be the ghost of that body and
must agree: a ghost that has respawned, or that declines, makes it fail at no cost, as the ritual says. Then the
user rolls.

- Critical success: the target lives with full Hit Points. The gem is spent.
- Success: the target lives with 1 Hit Point, and is clumsy 1, drained 1 and enfeebled 1. The gem is spent.
- Failure: nothing happens. The gem is kept.
- Critical failure: the gem shatters.

Dying, wounded and the stock damage bar are cleared on either success, and the ghost is put back in the body.

**Worn.** When the wearer's dying value reaches the value that kills, the gem on their neck rolls once with the
wearer's own best trained skill of the three, before death is applied. The same four results: on a success or
critical success the wearer does not die and stands as above, on a failure they die and the gem stays on the
body, on a critical failure they die and the gem shatters. A wearer trained in none of the three gets no roll.

**The spell.** `Resurrect`, rank 5, traits Uncommon, Healing, Ritual, no tradition lists (nobody learns it from
a slot yet). Its action needs caster level 8, takes 75 gp from carried coins (refused without it), and puts a
gem in the caster's free hand.

## Approaches

1. **A resurrection system used by the gem and the spell (chosen).** `CFResurrectSystem` holds the check, the
   degrees and the revive. The gem calls it from its ritual and from its wearer's death, and the spell only makes
   a gem. One place for the rules, and the future high level ritual has something to call.
2. The effect pipeline (`CFTargeting`, `CFCheck`, `CFDegreeEffects` on the gem). It skips the dead, has no
   timed ritual and no hook on a wearer's death, so most of it would be worked around.
3. The spell resurrects and consumes a gem. Ruled out: the user wants the spell to summon the gem.

## Left to the builder

- The gem's sprite (an existing gem or amulet, recoloured, with its credit), its `CFItem` level and rarity, and
  the `CFMagical` tag so Identify Magic treats it as a magic item.
- Where the worn hook goes in `CFDyingSystem` (before `MobState.Dead` is set), and a new revive path beside
  `ReviveAtOneHitPoint`, which refuses the dead.
- How the ghost is asked (a small window, as the ghost role and New Life windows do) and how long it has to
  answer.
- Sounds and a visual, reusing `CFVfxSystem.Healing` or the sigil.
- Tests: held on each degree, a respawned ghost, the worn roll, the spell's cost and level, and that the gem's
  loadout price is 100 gp.
- Docs: a row in `Projectinstructions.md`, the input table in `codebase.md` and the guidebook's `CFActions`
  page, and the roadmap.
