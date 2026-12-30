# CarpFinder magic items through level 10

Use the [Archives of Nethys equipment index](https://2e.aonprd.com/Equipment.aspx) to track PF2e coverage. Start with the Remaster and add distinct options from other books. Count each playable grade or variant once. Keep legacy names as search aliases where a remastered item replaces one. Record the book, source link, level, rarity, price, bulk, activation, duration, effect and acquisition route for each family. Record missing mechanics separately so an inert item never looks finished.

## What players can use

The potion shelf began with 17 entries, and has 35 more since 30 December 2026 (Potions and oils, below), in `Resources/Prototypes/_CF/Entities/Objects/Consumables/Potions/`. [Potions](https://2e.aonprd.com/Equipment.aspx?Category=15&Subcategory=18) are drunk or fed through `CFAlchemicalItemSystem`. Each has a formula, a cauldron recipe and a place in `CFLootPotions`. The cauldron recipes and ingredient choices are CarpFinder rules.

| Family | Levels | Current effect |
|---|---|---|
| [Healing](https://2e.aonprd.com/Equipment.aspx?ID=2943) | 1, 3, 6 | Minor, lesser and moderate heal 1d8, 2d8+5 and 3d8+10. All three use CarpFinder's thrown bottle and puddle rules. |
| [Resistance](https://2e.aonprd.com/Equipment.aspx?ID=2951) | 6, 10 | Lesser and moderate protect against one of acid, cold, electricity, fire or sonic damage for an hour. Each element has its own bottle. |
| [Quickness](https://2e.aonprd.com/Equipment.aspx?ID=2950) | 8 | Uses the same minute of Quickened as Haste. CarpFinder currently raises the action cap and does not restrict the extra action to Stride or Strike. |
| Gecko, Emergency Escape, Invisibility | 1, 1, 4 | Existing potions. Revisit Gecko's broad Athletics bonus and the Calmed approximation for fleeing when those rules support narrower effects. |

### The GM shopping list (29 December 2026)

The user's spreadsheet of 105 permanent items, levels 1 to 10. 90 are in the game, with their other grades some 145 entities. The other 15 are planned in [magic items, what is left](magic-items-plan.md), by the system each needs.

| File | Items |
|---|---|
| `Worn/rings.yml` | Ring of the Ram, Messenger's Ring, Ring of Sustenance, Bracelet of Dashing, Armbands of Athleticism |
| `Worn/gloves.yml` | Charlatan's Gloves, Healer's Gloves, Gloves of Carelessness |
| `Worn/cloaks.yml` | Coyote Cloak, Cloak of Illusions (Elvenkind), Cloak of Repute |
| `Worn/eyepieces.yml` | Obsidian Goggles (of Night), Crafter's Eyepiece, Tracker's Goggles, Glasses of Sociability |
| `Worn/headwear.yml`, `masks.yml` | Cassisian Helmet, Mage's Hat (of the Magi), Phylactery of Faithfulness, Demon Mask, Persona Mask |
| `Worn/necklaces.yml` | Pendant of the Occult, Diplomat's Badge, Charms of Resistance (Ring of Energy Resistance), Necklace of Fireballs, Necklace of Knives |
| `Worn/belts.yml`, `boots.yml` | Lifting Belt, Belt of Good Health, Arboreal Boots (Elvenkind), Boots of Bounding, Daredevil Boots |
| `Worn/aeon_stones.yml` | Dusty Rose Prism, Pearly White Spindle |
| `Worn/extradimensional.yml` | Spacious Pouch I and II, Sleeves of Storage, Knapsack of Halflingkind, Bag of Weasels |
| `Held/wonders.yml` | Everlight Crystal, Skeleton Key, Traveler's Any-Tool, Immovable Rod, Cloud Pouch (for the Horn of Fog), Decanter of Endless Water, Predictable Silver Piece, Miniature Campfire, Flask of Fellowship, Bottomless Stein |
| `Held/instruments.yml`, `figurines.yml`, `beads.yml` | Maestro's Instrument, Onyx Dog, Jade Serpent, Frozen Lava, the necklace's beads |
| `Objects/Shields/shields.yml`, `Weapons/Melee/Simple/knife.yml` | Sturdy Shields, Lion's Shield, Serpent Dagger (of Venom) |

What an item does while it is on is data: `CFWornMagic` (bonuses, resistances, Hit Points, terrain, actions, `held: true` for one that works in the hand). Its actions are in `Actions/magic_items.yml`. All are in `CFLootMagicItems` and in the merchant's shop. Where one differs from the book:

- Rings, bracelets and armbands use the glove slot, and aeon stones an ear or the head, until there are ring slots. Nothing counts investment.
- An hour in the book is 5 minutes. A daily action on a worn item comes back with a long rest, and on a held one after 15 minutes. The uses stay with the item, whoever has it.
- The Bag of Weasels gives you a weasel and keeps your item, where the book destroys it.
- Fireball beads and Frozen Lava spare your party, as our Fireball does.
- The Lion's Shield bites once in 90 seconds while it is raised, not each round of one minute a day.
- What an item lacks is marked `TBA` in its description.

### Movement gear (29 December 2026)

| Item | File | What it does |
|---|---|---|
| Winged Sandals (Winged Boots before the remaster) | `Worn/boots.yml` | Once a day, 10 minutes of flight at 30 feet. Catches a harmful fall once in 10 minutes (`CFGentleLanding`) |
| Cloak of the Bat | `Worn/cloaks.yml` | +2 to Stealth. Once a day, bat wings or a bat's shape for 10 minutes |
| Slippers of Spider Climbing | `Worn/boots.yml` | Every 5 minutes, a minute of climbing walls at 20 feet with no hands |
| Boots of Free Running | `Worn/boots.yml` | +1 to Balance and jumps. Once a day, a minute of running up walls at full Speed |
| Charlatan's Cape | `Worn/cloaks.yml` | +2 to Deception. Once a day, a teleport of up to 120 feet that leaves smoke at both ends for 12 seconds |

Where one differs from the book:

- Flight crosses holes, chasms and open sky. It does not go up a level.
- Flight that ends over a drop carries the flyer to floor within 60 feet, if there is any.
- The slippers follow the Archives of Nethys (level 7, 325 gp), not the spreadsheet (level 6, 225 gp). Greased walls do not stop them.
- The Cloak of the Bat has no Maneuver in Flight bonus, and hanging from a ceiling is `TBA`. The bat is a 4th rank Pest Form: no Strikes, AC 15 plus the level, weakness 5 to physical damage.

### Gear that reacts (29 December 2026)

| Item | File | What it does |
|---|---|---|
| Bracers of Missile Deflection, greater | `Worn/rings.yml` | +2 AC as a reaction to a ranged attack that would hit, not a critical hit. Once a day, or every 10 minutes |
| Bands of Force | `Worn/rings.yml` | +1 to AC and saves with no armor on. A Shove as a reaction to a critical miss in melee |
| Ring of Counterspells | `Worn/rings.yml` | Keeps one spell and spends it to counteract the same one |
| Backfire Mantle, greater | `Worn/cloaks.yml` | Reflex bonus against your own side's spells, resistance to its bombs' splash |
| Spellguard Shield, Forge Warden, Spined Shield | `Shields/shields.yml` | See Shields in `Projectinstructions.md` |
| Fighter's Fork, Retribution Axe | `Weapons/Melee/Martial/` | A trident with two lengths, and a greataxe with a grudge. The greataxe is a weapon of its own now, with a recipe and formula |

Where one differs from the book:

- The Bands' Shove takes no multiple attack penalty, and a bad roll never knocks their wearer down. Their Dexterity cap of +5 is left out: nobody passes it by level 10.
- The ring's reaction reaches 60 feet. It takes no focus spell. One found on an adventure may already hold Fireball, and the shop sells only empty ones.
- Shoot Spine rolls the user's class DC less 10, with the spikes' +1, out to 90 feet.
- The Forge Warden has GM Core's Hardness 8 and 72 Hit Points, not the spreadsheet's numbers. The Spined Shield is level 6 there, where the spreadsheet says 7.

### Wands, staves and cantrip decks (29 December 2026)

`MagicItems/Held/wands.yml`, `staves.yml` and `cantrip_decks.yml`. `CFSpellItem` on the item lists its spells with their ranks, and the item lends them as actions while it is in a hand. `CFSpellItemSystem` says who may cast and what the item pays. Rules after GM Core and Treasure Vault.

- **Wand** (`CFWand`): one cast a day by anyone with the spell on their list, with their own DC. A long rest of whoever carries it makes it ready, at most once in 15 minutes. Right-click a used one to overcharge it: one more cast, then a DC 10 flat check. A success breaks it (Repair, a Crafting check), a failure burns it out for good.
- **Staff** (`CFStaff`): a long rest prepares the one a spellcaster carries, with as many charges as their highest spell rank. A spell costs its rank, a cantrip nothing, and nobody else can cast from it. A prepared caster can give up one spell a day for its rank in charges. A spontaneous one pays 1 charge and a slot of the spell's rank when the charges run short, by itself.
- **Cantrip deck** (`CFSpellCards`): five cards for anybody, cast at rank 1 with DC 15 and +5.

Magic wands: Heal, Mystic Armor, Soothe, Invisibility, Haste, Fireball. Named wands: Legerdemain, Widening, Continuation, Shardstorm (Manifold Missiles), Hopeless Night, Teeming Ghosts, Smoldering Fireballs, Tailwind. Staves: Fire, Healing and Control with their greater grades, Phantasms, the Unblinking Eye, Providence, Spellstriker.

Where one differs from the book:

- Durations are our spells': Continuation makes 10 minutes 15. Tailwind and False Vitality last 40 minutes for the book's 8 hours.
- Shardstorm fires by itself at the nearest enemy, one shard every 6 seconds. It stops when the wand leaves the hand.
- Legerdemain's limelight follows its owner for a minute with no action to keep it up. A creature that shakes it off is not caught again.
- Darkness (the spell) is a gas with `darkens`, on the tiles it covers. It does not put out lights: no light counts in it, whatever its rank.
- The Staff of Phantasms casts Dizzying Colors, Blur and Invisibility, Providence casts Sanctuary and Calm, the Unblinking Eye Read Aura, Greater Control Paralyze and the Spellstriker Runic Weapon, in place of spells the game lacks.

### Small items and the GM Core gaps (29 December 2026)

68 entities: what was left of the list's small items, and most of the GM Core items the list left out. What is still missing of every book is in [the catalogue](magic-items-catalog.md).

| File | Items |
|---|---|
| `Worn/necklaces.yml` | Choker of Elocution and greater, Collar of the Shifting Spider, Channel Protection Amulet, Primeval Mistletoe, Shining Symbol and Symbol of Conflict with their greater grades |
| `Worn/belts.yml` | Retrieval Belt and greater, Dancing Scarf and greater, Entertainer's Cincture |
| `Worn/cloaks.yml` | Clandestine Cloak and greater, Cloak of Immolation (cursed), Living Mantle, Accolade Robe |
| `Worn/headwear.yml`, `eyepieces.yml`, `gloves.yml` | Crown of Witchcraft, Eyes of the Cat, Lover's Gloves, Clawed Bracers, Handwraps of Mighty Blows (three grades) |
| `Worn/rings.yml`, `aeon_stones.yml` | Ring of Lies, Ring of Sigils, Shadow Signet, five aeon stones (Consumed, Preserving, Delaying, Nourishing, Sprouting) |
| `Held/ways.yml` | Rope of Climbing (three grades), Marvelous Miniature ladder and chest, Insistent Door Knocker |
| `Held/wonders.yml`, `beads.yml` | Thurible of Revelation and moderate, Madcap Top, Eternal Eruption (three grades) |
| `Held/staves.yml` | Animal, Mentalist's, Fluid Form, Elemental Power, Protection and Summoning with their greater grades, Verdant |
| `Armor/`, `Shields/shields.yml` | Electric Eelskin, Moonlit Chain, Tideplate, Dragonslayer's Shield, Force Shield |
| `Weapons/` | Bloodletting Kukri (and the plain kukri), Gloom Blade, Caterwaul Sling |

Where one differs from the book:

- The Cloak of Immolation looks like a clandestine cloak until it is identified. Fire damage sets its wearer burning. It can be taken off. The shop never sells it.
- The Rope of Climbing is aimed at an open spot within 10 feet. It goes up to the first floor beside that spot, five levels at most, or down a hole, and stays for 10 minutes. The miniature ladder reaches one level.
- The Insistent Door Knocker stays on the door it makes until someone takes it off, which puts the same wall back. It refuses a wall more than one tile thick, or with no open floor behind it.
- The Marvelous Chest becomes its key when it is closed with nothing but items in it, up to its Bulk limit. The key turns back into the chest once. The key has no price.
- The Symbol of Conflict casts Bless and Bane once a day each.
- The Dancing Scarf costs 2 actions and asks for no Performance check first.
- An item that would let its wearer Refocus better gives 1 Focus Point back.
- The Dragonslayer's Shield's Will bonus counts against every fear effect, not a dragon's alone.
- The Thurible burns without incense to buy.

### Runes (30 December 2026)

71 rune items: 36 weapon runes, +2 weapon potency, 24 armor runes, 7 for clothes, shoes and clan daggers, and 3 reinforcing runes for shields. Each has an item (`Entities/Objects/Runes/`), an Attach recipe and a formula, and they turn up in crates (`CFLootRunes`). What each does is in `Items/property_runes.yml`, `armor_runes.yml` and `accessory_runes.yml`, with its Archives of Nethys page above it. Tests: `CFPropertyRuneTest`.

- A weapon or armor holds as many property runes as its potency. Clothes, shoes and clan daggers hold one and need no potency. A greater grade takes the lesser's place.
- Reinforcing adds to the shield's own numbers up to its caps. A better grade starts from the shield's own numbers again.

Where one differs from the book:

- Returning only brings back a weapon thrown in combat mode, so one can still be tossed to a friend.
- Shifting is a right-click on the weapon in hand. It takes only common, mundane melee weapons with the same hands, and refuses a shape that one of its other runes could not go on. The new shape sells for what the first weapon was worth.
- Extending needs a clear line to the target.
- Authorized takes its owner from whoever attaches it.
- Merciful does not hold back persistent damage from other runes.
- Deflecting works while the weapon is held. It does not ask for a parry first.
- Energy vulnerability does not check whether the target resists that energy.
- Grievous bows and swords last twice as long, and a grievous knife slows for 18 seconds.
- Pacifying, Cunning and Conducting work by themselves. Conducting takes the energy of any spell cast in the last 6 seconds.
- Advancing gives 2 seconds of leaving reach with no reactions, not a Stride. Gliding is no fall damage and 25 feet more for Grab an Edge.
- Convincing and Menacing count for all of Diplomacy and Intimidation. Moonweave counts for spells only.
- Swallow-Spike only answers a grab.
- The three clan dagger filigrees are named for what they show, not for gods. The oath filigree always takes the refusal: the damage.
- An hour is 5 minutes here, as with other items.

### Potions and oils (30 December 2026)

34 potions (`Potions/wondrous.yml`), the potion patch and 21 oils (`Oils/oils.yml`), each brewed (`Recipes/Reactions/brews_wondrous.yml`) but the patch, and all in crates (`CFLootWondrousPotions`, `CFLootOils`). Tests: `CFDraughtTest`.

A potion that lasts is a draught (`Potions/draughts.yml`): an unseen entity with `CFWornMagic` inside whoever drank it. Oils are `CFOil` on the bottle and `CFOiled` on the item. An hour is a full hour here, as with the resistance potions.

Where one differs from the book:

- Shrinking has no onset, and its size is only size: the gear's Bulk stays.
- Leaping is 20 feet more to every Leap. Hovering is a fly Speed of 10 feet.
- Sure-Step's uneven ground is left out. Swimming, like all swimming here, is in water tiles.
- Retaliation answers unarmed Strikes and, from moderate, melee Strikes from beside the drinker. Touch spells do not set it off.
- Grounding answers electricity that would hurt an ally, for the damage only, and waits 15 seconds.
- Minute Echoes hears everything within 30 feet for the whole minute, with no Seek.
- Truth has no compelled answers: a failure means no lies, which is for the players to keep, and an examine line says so.
- Roaring's bullhorn is left out.
- A shared memory is up to 500 characters its giver writes. It is in the admin log.
- The patch goes on for free, and stays until it is used or another takes its place.
- Potency gives its runes' numbers and no property rune slots.
- Mending gives a shield 10 Hit Points, or mends a broken wand or toolkit.
- Revelation keeps its target from being concealed or hidden for a minute, as Homing Beacon does.
- Swiftness quickens whoever puts it on, not whoever holds the weapon.
- Weapon-Weird does not change what a class feature asks of a weapon's group, only proficiency and critical specialization. A shield is not one of its groups.
- Lockpicker's bonus is an item bonus.
- Serpent oil is for sticks, clubs, flails, belts and neckwear, of any size.
- Ownership's red hands last 30 minutes.
- Oils are not for the potion pouch.

### Stone of Encouragement

This is a CarpFinder artifact from [Payton82341's PR #7](https://github.com/AvianSnow/CarpFinder/pull/7). The [contributor's commit](https://github.com/Payton82341/funycarp/commit/711d463578c3e214dd590cd6b8ebfcd7f5782183) supplies a marble block prototype and a test. It references missing action and speech code. The local version uses `CFStoneOfEncouragement` under `MagicItems/Held/`. Keep the author credit and use that path because Git ignores directories named `Artifacts`.

- Find it in `CFLootCommon`. Level 4, Rare, 75 gp and weight 0.05 are CarpFinder balance choices. The crate filters by the party's level plus one and its remaining copper. The level filter opens at party level 3, but the normal 40% coin split leaves too little in a level 3 crate. A level 4 Severe encounter leaves 78 gp for items, enough for a 75 gp stone if it is picked early. Its weight is about 0.47% of the full table before filtering. The shop cannot order it. Players can pass it on or sell it.
- The stone whispers every 30 seconds in hand, with the usual nearby whisper range. It never speaks as the character. Putting it away stops the whispers.
- Take Heart spends one action. It grants a +1 status bonus to AC, attacks, damage, saves, Perception and skills for six seconds. The five-minute cooldown belongs to the stone. The explicit bonus list avoids extra weapon dice and overlapping categories in the original test.

## Next batches

1. **Finish potion coverage.** Done for the books we have the notice of (30 December 2026). What was left out is in [the plan](magic-items-plan.md).
2. **Held and worn gear.** Begun: see the GM shopping list above and [what is left](magic-items-plan.md). Use [held items](https://2e.aonprd.com/Equipment.aspx?Category=21) for activations with charges and cooldowns. Add [worn gear](https://2e.aonprd.com/Equipment.aspx?Category=41) with investment, a ten-item daily limit, and rules for losing the benefit on removal. Start with bonuses to a single skill or sense. Test removing, transferring, re-equipping and resting, plus stacking with existing potency and resilient runes.
3. **Spell items.** Build [scrolls](https://2e.aonprd.com/Equipment.aspx?Category=15&Subcategory=52) on existing spell effects. Check tradition, rank, targeting, cancellation and authorization before consuming the scroll. Then add [wands](https://2e.aonprd.com/Equipment.aspx?Category=34) with daily use and overcharge, followed by staves and their preparation and charges. Keep spell pages as their own mechanic.
4. **Attached and single-use items.** Start with [talismans](https://2e.aonprd.com/Equipment.aspx?Category=15&Subcategory=19), oils and magical ammunition. Specify valid hosts, triggering events and consumption. Test swapping the host, missing a target, cancelling, and multiple triggers on one strike. Follow with spellhearts.
5. **Expand the catalog.** Work through specific magic weapons, armor, shields, remaining rune grades, utility gear, alchemical grades and the rest of the equipment index by source. Track rare, unique and story-specific items separately from shop stock. Keep names and art credits with their sources, and identify any content that needs replacement art or setting adaptation.

## Checks for each batch

- Keep related variants in one file. Use existing art with its credit or a plain white placeholder where no suitable art exists.
- Brew a new potion with a reaction in `Recipes/Reactions/brews.yml` and `CFBottledBrew` on the item. Its makings cost 40 to 60 percent of its price (`CFBrewTest`).
- Test the shop, loot weight, treasure budget, Identify Magic, status stacking, duration, and loss of item-granted actions where applicable. Build both sides, run the focused integration tests, then join a local round with `startround` for at least three minutes.
