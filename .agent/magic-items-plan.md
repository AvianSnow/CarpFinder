# Magic items: what is left of the GM shopping list

The user's spreadsheet of 29 December 2026 lists 105 permanent magic items of levels 1 to 10. 90 of them are in the game (see [magic items](magic-items.md)). The other 15 are here, sorted by the system they wait for. The numbers count spreadsheet items, not grades.

The user has also asked for every other PF2e magic item of level 0 to 10. They are listed by book in [the catalogue](magic-items-catalog.md), and "After the list" below says in what order to take them.

Do the steps in this order: each is playable alone, and the first three open the most items for the least work. Read an item on Archives of Nethys before building it. Write its text in our own words, name no god or place, and give everything it does something to see and hear.

| Step | Builds | Opens |
|---|---|---|
| 1 | Casting a spell from an item (done) | 0 |
| 2 | Reactions and shield effects from gear (done) | 0 |
| 3 | Movement from gear (done) | 0 |
| 4 | Small items, each with one thing of its own (done but one) | 1 |
| 5 | Spellhearts | 3 |
| 6 | Tools for casters | 4 |
| 7 | Wayfinders and aeon resonance | 3 |
| 8 | Disguise and illusion | 4 |
| 9 | Ring slots and investment | 0, but it lets a character wear more of them |

## Step 1. Casting a spell from an item — done (29 December 2026)

Wands, staves and cantrip decks: see "Wands, staves and cantrip decks" in [magic items](magic-items.md). What is left of it:

- Spells the staves lack: Illusory Disguise, Illusory Object, Illusory Creature, Item Facade (Phantasms); See the Unseen, Translate (Unblinking Eye); Augury, Create Food, Create Water, See Invisibility, Status (Providence); Clear Mind, Sound Body (Greater Healing); Stupefy, Enthrall, Suggestion (Control); Echoing Weapon, Acid Grip, Telekinetic Maneuver (Spellstriker). Add each as its spell lands, and take out its stand-in.
- The greater staves of Phantasms, the Unblinking Eye and Providence, which would hold little else.
- The Spellstriker Staff's burst when a Spellstrike misses.
- Trick Magic Item for wands and staves. Scrolls, which can use the same components (Scroll Thaumaturgy, Striker's Scroll).
- A Force Barrage that grows with rank, and then a rank 3 Shardstorm wand.

## Step 2. Reactions and shield effects from gear — done (29 December 2026)

All nine: see "Gear that reacts" in [magic items](magic-items.md). Nothing is left of it. `reactions` on `CFWornMagic`, and `whileRaised` and `onBlock` on `CFShield`, take the next such item as data.

## Step 3. Movement from gear — done (29 December 2026)

All five: see "Movement gear" in [magic items](magic-items.md). `!type:CFFlightEffect`, `!type:CFWallClimbEffect` and `CFTranslocate` take the next such item as data. They also open:

- Warp Step and other teleports of the caster: an action with `CFTranslocate`.

## Step 4. Small items — done but one (29 December 2026)

See "Small items and the GM Core gaps" in [magic items](magic-items.md). Left of the list: the **Bag of Cats**, a summoned leopard, which needs a stat block, art and its book's licence notice. Its curse is the Bag of Weasels'.

GM Core items passed over on the way, and what each waits for:

| Item | What it needs |
|---|---|
| Doubling Rings | One weapon's runes read by the weapon in the other hand, and two ring slots |
| Smoothing and Envisioning aeon stones | A reroll of a flat check, and a sense that shows what is behind a wall |
| Horseshoes of Speed, Barding of the Zephyr, Collars of Empathy and Inconspicuousness | `CFWornMagic` on what a pet wears |
| Bottled Air | A bubble of air that keeps gases off its holder |
| Twining Staff, Chaplain's Cudgel | A weapon that is two items, and one that heals when it hits |
| Staff of Illumination, Staff of the Dead | Most of their spells |
| Marvelous Miniature boat and horse | Boats, and a rideable horse for a day |

## Step 5. Spellhearts

**Items:** Jolt Coil or Flaming Star, Phantasmal Doorknob, Warding Statuette.

A spellheart is fixed to a weapon or armor and does something different on each. `CFImplementAttachSystem` already fixes one item to another: use its container and verbs with a container of its own, one to an item. `CFSpellheart` has `onWeapon` and `onArmor`, each a `CFWornMagic` block plus an `onHit` or `onCritical` list. The cantrip is an action, and the ranked spell a day is step 1's.

## Step 6. Tools for casters

| Item | What it needs |
|---|---|
| Ring of Wizardry | Slots that come and go with the item. `CFSpellbookSystem.SetSlots` on the main entry for arcane casters. It works from the next long rest after it goes on, or taking it off and on would refill slots |
| Endless Grimoire | One more prepared spell, the same way |
| Book of Lingering Blaze, Book of Warding Prayers | A once a day spellshape that needs the book in hand |

## Step 7. Wayfinders and aeon resonance

**Items:** Wayfinder, Archaic Wayfinder, Wayfinder of Rescue. The name belongs to Paizo's setting, so ours is a **stone compass**. Check that with the ORC and OGL notices before naming it.

One slot that takes an aeon stone. The stone keeps its effect and adds `resonant`, a second `CFWornMagic` block that works only in the compass. The two stones we have are the first. The compass gives Light and points north. Rescue's Heal is step 1's.

## Step 8. Disguise and illusion

**Items:** Hat of Disguise, Ring of Discretion, Ventriloquist's Ring, Deck of Illusions.

1. **Looking like someone else.** `CFHumanoidFormComponent` already shows another ancestry's body. Add a name that examine and speech use, and the Perception check against the wearer's Deception DC that sees through it. Decide with the user first: a false name in chat is a tool for grief as much as for play, so the admin log must always have the real one.
2. **Hidden gear.** Ring of Discretion: the client leaves out the armor and holstered weapons of a wearer who is not in a fight.
3. **A voice from elsewhere.** Say the line at a point within 60 feet. Logged under the speaker.
4. **Illusory creatures.** A body that cannot hurt or be hurt and is gone at a touch. The AI has to be fooled, so GOAP's sight sensor treats it as a target until it is disbelieved.

## Step 9. Ring slots and investment

Rings, bracelets and gloves share the one glove slot, and aeon stones use an ear or the head, so a character cannot wear a ring and gloves at once.

1. Two ring slots and a wrist slot in the `human` inventory template, as a marked edit, with their HUD slots (`CFGameHud.ClaimSlotGroups`). Every species template that copies `human` needs them. Then change `slots` in `Worn/rings.yml`.
2. Investment: at most 10 worn magic items work. An `Invested` trait on the items and a count in `CFWornMagicSystem.Begin`: the eleventh says so and does nothing. With today's slots nobody can reach 10, so there is no use for it before the ring slots.

## After the list

Every import follows the checklist in `Projectinstructions.md`, and [the catalogue](magic-items-catalog.md) is written again after each batch with `python .agent/port-scripts/magic_catalog.py`. In this order, because each group shares one system and opens the most pages:

1. **Property runes** — done (30 December 2026) for the books we have the notice of: see Runes in [magic items](magic-items.md). Left out, by what each needs:
   - Ready and Portable: time to put armor on, which we do not have.
   - Raiment, and Sinister Knight's disguise: step 8.
   - Mobile, Magnetizing: terrain that counts for one creature or between two.
   - Self-Sealing: environmental damage and air as one thing.
   - Coating: a store of poisons and oils on the weapon. Do it with the oils.
   - Flurrying: the monk trait. Preserving: food that spoils.
   - Bane for celestials and monitors, which we have none of. Shrink for Size-Changing. The greater Trackless.
2. **Potions and oils** — done (30 December 2026) for the books we have the notice of: see Potions and oils in [magic items](magic-items.md). Left out, by what each needs:
   - Potion of Disguise: step 8. Stable Form: something to be stable against.
   - Tentacle: a grab from a distance by a character. Shared Life: damage split between two.
   - Eidetic, Rebirth, Anticorrosion: a rule of their own each.
   - Oil of Dynamism: animated objects. The moderate Serpent Oil: a python.
   - The moderate Oil of Ownership and Potion Patch differ from the lesser in nothing we count.
   - The Coating rune, now that there are oils to keep in it.
3. **Magical ammunition**: a `CFDrinkEffects`-like list on the arrow, run by the Strike.
4. **Scrolls**: `CFSpellItem` already pays for a cast. A scroll is one that is used up. Magic wands of the other spells are data.
5. **Talismans**: one system (a slot on a weapon, armor or shield, a trigger and a list), some 200 pages.
6. **Spellhearts** (step 5), then the staves, worn and held items book by book: Treasure Vault, Impossible Magic, Battlecry!.
7. **Grimoires, tattoos, banners' magic**: each a small system of its own.

Books without a notice in `licenses/` come last: find each one's notice first. Artifacts, relics and intelligent items are the GM's to give, and are not planned.

## Parts missing from items in the game

Each says `TBA` in its description. Search for it under `MagicItems/`.

- Step 1 finishes the Skeleton Key's Knock, the Messenger's Ring's animal messenger and the greater Mage's Hat's summon.
- Several items name a spell the game lacks, listed in the description.
- The Lifting Belt's boulder throw, a familiar's place in the Sleeves of Storage, and the 2 hour rest of the Ring of Sustenance each need a rule of their own.
