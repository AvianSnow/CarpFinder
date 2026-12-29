# Magic items: what is left of the GM shopping list

The user's spreadsheet of 29 December 2026 lists 105 permanent magic items of levels 1 to 10. 54 of them are in the game (see [magic items](magic-items.md)). The other 51 are here, sorted by the system they wait for. The numbers count spreadsheet items, not grades.

Do the steps in this order: each is playable alone, and the first three open the most items for the least work. Read an item on Archives of Nethys before building it. Write its text in our own words, name no god or place, and give everything it does something to see and hear.

| Step | Builds | Opens |
|---|---|---|
| 1 | Casting a spell from an item | 15 |
| 2 | Reactions and shield effects from gear | 9 |
| 3 | Movement from gear | 5 |
| 4 | Small items, each with one thing of its own | 7 |
| 5 | Spellhearts | 3 |
| 6 | Tools for casters | 5 |
| 7 | Wayfinders and aeon resonance | 3 |
| 8 | Disguise and illusion | 4 |
| 9 | Ring slots and investment | 0, but it lets a character wear more of them |

## Step 1. Casting a spell from an item

**Items:** Cantrip Deck. Wands: Legerdemain, Widening, Continuation, Manifold Missiles, Tailwind, Hopeless Night, Teeming Ghosts, Smoldering Fireballs. Staves: Fire, Illusion or Divination (level 4), its level 8 grade, Healing, Greater Healing, Providence, Spellstriker.

**Now:** a cantrip in `CFWornMagic.actions` already works, as the Mage's Hat shows, because a cantrip costs no slot. A ranked spell does not: `CFSpellSystem.HasSlot` and `TrySpendCast` look for a slot of the caster's.

**Build**

1. `CFItemSpellComponent` on the spell's action, added as the item gives it: `item`, `rank`, and who may use it. `HasSlot` and `TrySpendCast` ask it first and take no slot. The rank it is cast at comes from the item, never from a client's request.
2. `CFWandComponent` on the item: `spell`, `rank`, `used`, `overcharged`. One cast between long rests. A second is a DC 10 flat check: on a success the wand is broken, on a failure destroyed. A long rest of whoever carries it resets it, as `CFDailyUseSystem.Restore` does for actions.
3. Who may use one: the spell must be on a tradition the character casts from (`CFCastingEntries`), and its attack bonus and DC are the character's own. Trick Magic Item can come later.
4. `CFStaffComponent`: a list of spells by rank, and charges. At a long rest a spellcaster who holds it prepares it: charges equal to their highest spell rank. A prepared caster may give up a slot for more. A cast spends charges equal to the spell's rank, and a cantrip none. One staff to a person a day.
5. The special wands are each an effect list run after the cast, on `CFSpellCastEvent`: Widening adds to `CFSpellshapeSystem.AreaFeet`, Continuation lengthens, Smoldering leaves `CFSmoke`, Manifold repeats the bolts each 6 seconds.
6. The Cantrip Deck is five cards in a `Storage`, each one cast and then gone.

**Missing spells:** see "More spells" in `roadmap.md`. A staff leaves out a spell the game lacks and says `TBA`.

**Tests:** a wand takes no slot, works once, breaks on its overcharge, and is refused to someone of the wrong tradition; its DC follows whoever holds it; a staff's charges follow the caster's rank; a forged rank in the request does nothing; handing a wand over does not refresh it.

This also makes scrolls possible (Scroll Thaumaturgy, Striker's Scroll).

## Step 2. Reactions and shield effects from gear

**Items:** Bracers of Missile Deflection, Bands of Force, Ring of Counterspells, Spellguard Shield, Forge Warden, Spined Shield, Backfire Mantle, Fighter's Fork, Retribution Axe.

**Build**

1. `reactions` on `CFWornMagic`, a list of `CFReaction` entries. `CFReactionSystem` keeps a creature's reactions by source. Add them under the item's source as it goes on, and take them away as it comes off. They then show on the Reactions tab with the rest.
   - Missile Deflection: a `+2` to AC when a ranged Strike would hit, as Nimble Dodge, for ranged weapons only.
   - Bands of Force: the Shield cantrip's block as a reaction, and `+1` to AC and saves. They count as armor, so they give nothing over armor.
   - Counterspells: `trigger: EnemyCastsSpell` for the one spell stored in the ring. Storing it spends the slot.
2. `whileRaised` bonuses on `CFShield`, read where `CFShieldSystem.RaisedBonus` is: Spellguard's saves against targeted spells, Forge Warden's fire resistance for its holder and allies beside them (an entry from `CFAuraSystem.Add`, gone as it is lowered).
3. `onBlock` on `CFShield`: an effect list run on the attacker (Forge Warden's 2d6 fire).
4. Spined Shield: a count of spines that each take 6 damage from a block, and a ranged Strike that spends one. They grow back at a long rest.
5. Backfire Mantle: a bonus and a resistance that only count against effects whose user is an ally. `CFEffectSystem` knows the user. Harmful effects skip allies by default, so this matters for bombs and surfaces most.
6. Fighter's Fork: a free toggle on the weapon that adds or drops Reach. `CFDamageMode` is the example.
7. Retribution Axe: extra damage against the last creature that hurt its holder, from `CFDamagedEvent`.

**Tests:** each reaction fires only while the item is on, and only when it changes the outcome; the shield's effects end as it is lowered, dropped or broken.

## Step 3. Movement from gear

**Items:** Winged Boots, Cloak of the Bat, Slippers of Spider Climbing, Boots of Free Running, Charlatan's Cape.

1. **Flight for a while.** `CFGrantMovement.flyFeet` gives flight for good. Add `!type:CFFlightEffect` (`feet`, `durationSeconds`), kept as `FlyUntil` and read by `CFCreatureFlightSystem`. Warn 6 seconds before it ends. When it ends over nothing, the wearer glides to the nearest floor or drops with half damage. This also opens the Potion of Flying. Winged Boots' safe fall is a `FallFeet` bonus.
2. **Walls.** We have ladders but no wall climbing. Let a creature with a climb Speed climb one z-level at a wall with floor above it, through the same check ladders use. On a map with one level the slippers give a climb Speed and ignore holes beside a wall.
3. **A short teleport.** `!type:CFTeleportEffect` to a point in sight within range, on the same level, onto open floor, checked on the server. It never crosses a wall the user cannot see past. Charlatan's Cape leaves `CFSmoke` at both ends. This also opens Warp Step.

**Tests:** flight ending over a chasm never kills outright; a teleport into a wall, off the map or out of sight is refused and costs nothing.

## Step 4. Small items

| Item | What it needs |
|---|---|
| Choker of Elocution | `languages` on `CFWornMagic`, taken back as it comes off, unless known another way |
| Retrieval Belt | A one-item slot on the belt, and an action that moves the item to a free hand. `CFQuickItemSystem` does the drawing already |
| Collar of the Shifting Spider | The same slot for an elixir, and an action that runs its `CFDrinkEffects` for half as long. Mutagens come with the Alchemist |
| Rope of Climbing | An action at an opening: a ladder entity between two levels for 10 minutes, which anyone can climb |
| Marvelous Miniature (chest) | `CFUnfolds` with a way back, that keeps what is inside. The campfire works now, and the ladder waits for the rope |
| Insistent Door Knocker | A door set in a wall for a while. It must refuse the edge of a map, `Invulnerable` walls and a dungeon's core |
| Bag of Cats | A summoned leopard, which needs a stat block and art. Its curse is the Bag of Weasels' |

## Step 5. Spellhearts

**Items:** Jolt Coil or Flaming Star, Phantasmal Doorknob, Warding Statuette.

A spellheart is fixed to a weapon or armor and does something different on each. `CFImplementAttachSystem` already fixes one item to another: use its container and verbs with a container of its own, one to an item. `CFSpellheart` has `onWeapon` and `onArmor`, each a `CFWornMagic` block plus an `onHit` or `onCritical` list. The cantrip is an action, and the ranked spell a day is step 1's.

## Step 6. Tools for casters

| Item | What it needs |
|---|---|
| Ring of Wizardry | Slots that come and go with the item. `CFSpellbookSystem.SetSlots` on the main entry for arcane casters. It works from the next long rest after it goes on, or taking it off and on would refill slots |
| Endless Grimoire | One more prepared spell, the same way |
| Shadow Signet | A free toggle, as a spellshape: the next spell attack is against the Fortitude or Reflex DC. `CFCheck.defense` read through the caster |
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

## Parts missing from items in the game

Each says `TBA` in its description. Search for it under `MagicItems/`.

- Step 1 finishes the Skeleton Key's Knock, the Messenger's Ring's animal messenger and the greater Mage's Hat's summon.
- Several items name a spell the game lacks, listed in the description.
- The Lifting Belt's boulder throw, a familiar's place in the Sleeves of Storage, and the 2 hour rest of the Ring of Sustenance each need a rule of their own.
