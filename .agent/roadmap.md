# CarpFinder roadmap

What is still open. Rebuilt on 19 December 2026 around what is missing, not what is done: how each part landed, and every note from before that day, is in `roadmapold.md` (last section, "The roadmap as it stood on 19 December 2026"). That file is not loaded each session; read it for history.

Rules come from the Remaster on https://2e.aonprd.com/. Structure and art come from `C:\project\crystall-punk-14` (read-only).

How to use this file:

- Check here before starting a feature. When something lands, delete its line here and add a short note of how it landed to `roadmapold.md`.
- Do not add "not played yet" or "not tested" lines. Say it in the reply to the user instead.
- An option that cannot work in play keeps its flavour text and the word `TBA`, so `TBA` can be searched for. `python .agent/port-scripts/feature_scan.py` counts what works, per class and ancestry. `CFFeatureCoverageTest` stops placeholders coming back.

Start with progression to 10, burrowing, swimming, mounts and fishing. Then resume the remaining sections. Build both sides, run targeted tests and join a local round for at least three minutes per stage. Record issues and commit each verified stage locally without pushing.

Order: Part 1 is the Pathfinder rules still missing, most-used first. Part 2 is the game around them. Part 3 is small rule shortcuts to fix when the system is next touched.

## Part 1: Pathfinder 2e rules we do not have yet

### 1.1 Core rules

The big systems. Each one unlocks options that say `TBA` today, listed after it.

- [ ] **Options through level 10.** Import class features and feats through 10, including Ever Ready, Thaumaturge adepts, advanced domain, bloodline and revelation spells, and the Mothfolk's level 9 feats.
- [ ] **Burrowing.** Show digging with a sprite overlay during burrow movement. Keep the mover on the same z-level with normal collision.
- [ ] **Swimming and breathing water.** Use RMC-14 and Trieste-Port-14 as references for water movement and physics. Waiting: 12 heritages (Seaweed Leshy, Tunnelflood Kobold, Wetlander Lizardfolk, Wavediver Tengu, Riverside Tripkee, Shoreline Strix, Undine, the Azarketi, Lotus Leshy, Rainfall Orc), Convergent Tides, Flood Stance, Student of Water, Swan Dive, Diving Armor, Amphibious Form and Construction, Raging Athlete, Flamboyant Athlete, Naval Training, Mobile Thralls' swim Speed, Aquatic Elf Warrior, Mariner's Fire, Marsh Runner.
- [ ] **Flying and gliding.** Decided: flying is over open sky, chasms and holes. Needed, in order:
    - A `Flying` trait and a fly Speed on `CFCombatant`: never slips over the void, a chasm or a hole. Monsters set it in YAML; characters get it from a grant (bring back `CFGrantMovement`).
    - A flyer hangs a while over an opening before it must roll (`CFLedgeGraceSystem`).
    - Walls, windows and hard structures still block a flyer.
    - GOAP: a flyer's paths may cross open sky; one that loses the trait mid-air slips like anyone.
    - Then the options: Fledgling Flight, Soaring Flight, Leshy Glide, Tripkee Glide (a slow, drifting fall), True Flight and Perpetual Flight (Mothfolk), Glider Form (Summoner), and monsters with a printed fly Speed (the Juvenile Horned Dragon).
- [ ] **Size.** Stored and unused: no reach, space or limit on Shove, Grapple and Trip by size, and no bigger body. Waiting: Larger Than Life, Increased Size, Shrink Down, Powerful Shove, Titan Wrestler, Inevitable Return's size check, Pixie's size, the grizzly bear's Large body.
- [ ] **Hero Points.**
- [ ] **Mounts and riding.** Check RMC-14's vehicles and Fallout 14's horses for riding and dismounting. The Ride feat, Faithful Steed, Acclimated Mount, Galloping Launch, Steed Form, Rough Rider, a goblin dog. Barding needs a pet slot and an AC path (`ArmorFromEquipment` is off for creatures with printed AC), so `CFRatArmor` cannot be worn.
- [ ] **Conditions still missing:** petrified, stunned with a duration, retching to end sickened. Deafened does not make a creature immune to auditory effects, and fascinated does not end when it is attacked.
- [ ] **Confused and controlled exist, but nothing causes them yet.** Add Confusion at rank 4. Move No! No! I Created You!, End It!'s fleeing and Panic the Dead's fleeing onto the real conditions.
- [ ] **Afflictions:** nothing cures one yet (Treat Poison and Treat Disease give a bonus only; spells and items should call `CFAfflictionSystem.Cure`). No virulent trait, no curses, no poisons as items or on a weapon (Poison Weapon, the Toxicologist), no poison on the dragon's jaws. Plague's sickened runs out on its own timer. Heritages: Sewer Rat's disease immunity, Created Fleshwarp, Irongut Goblin.
- [ ] **Weaknesses on monsters.** None prints one yet. Recall Knowledge tells only level, weakest save and AC, so feats that reveal weaknesses or resistances have nothing to show (Whispers of Weakness, Esoteric Warden, Monster Warden).
- [ ] **Immunities left:** to healing, to nonlethal attacks, object immunities. A spell attack that crits a creature immune to critical hits is treated as a plain hit, effects and all.
- [ ] **Light and senses left:** concealment from smoke, fog and rain, and heritages that see through it (Smokeworker Hobgoblin, Stormtossed Tengu, Murkeyed Azarketi). Light does not pass between z-levels. A companion or eidolon has no senses of its own. Darkvision Elixir does nothing for a creature with low-light vision. Bright Fetchling and the others shed light, and none can put it out. Shadow Blending and Shroud of Night's dimmer light. GOAP still finds creatures in the dark (the `Light` influence layer is not built).
- [ ] **Cover left:** objects get no cover, tables count as walls, GOAP never seeks cover, the HUD does not show it. Options waiting: Phalanx Formation, River Carving Mountains, Take Cover in forest (Woodland Elf, Woodstalker Lizardfolk), the Take Cover half of the Gunslinger's reloads.
- [ ] **Line of effect.** A spell without an area fill still passes through walls: the `CFTargeting` flag exists and no spell turns it on.
- [ ] **Difficult terrain left:** nothing on the maps is tight or stony (Tunnel Rat, Rock Runner), GOAP paths do not avoid it, Balance is not an action (Jungle Strider, Rock Runner).
- [ ] **Rarity and access, and retraining.** Decide whether rarity limits what a character can buy; that is the other half of the weapon familiarity feats.

### 1.2 Actions everyone has

- [ ] **Social skill actions against NPCs:** Make an Impression, Request, Coerce, Lie, Sense Motive. They need NPC attitudes first (1.8). Waiting: about 25 general and skill feats (Charming Liar, Glad-Hand, Group Coercion, Hobnobber, Lie to Me), Ant, Sweetbreath and Witch Kholo, Songbird Strix, Runtboss and Warmarch Hobgoblin, Draconic Sycophant, Fey Fellowship.
- [ ] **Downtime actions:** Earn Income, Gather Information, Decipher Writing, Learn a Spell, crafting over days.
- [ ] **Balance, Squeeze, Impersonate, Palm an Object, Command an Animal:** nothing to act on yet.
- [ ] **Decide what, if anything, these become in real time:** Ready, Delay, Point Out, Avert Gaze, Arrest a Fall.
- [ ] **Stealing and sabotage beyond Steal:** damaging what a creature holds. Mug, Plant Evidence, Sabotage, Magpie Snatch, the Deft epithet's Steal.
- [ ] **Disguises and performing in a fight:** Scoundrel's Surprise, Wolf in Sheep's Clothing, Quick Disguise, Impersonator Android, Anthropomorphic Shape. Fascinating Performance, Focused Fascination, Enjoy the Show, the Battledancer style.
- [ ] **Identify Magic left:** the item's name still shows; Identify Alchemy, curses, Quick and Assured Identification, the Seer Elf's bonus.
- [ ] **Escape** takes no multiple attack penalty, and a restrained creature is not limited to Escape as its only attack.

### 1.3 Character options that still say TBA

Counted on 23 November 2026 with `feature_scan.py`; run it again before trusting these.

| Option | Total | Works | Still `TBA` |
| --- | --- | --- | --- |
| Heritages | 149 | 115 have an effect | 34 do nothing, more miss a part |
| Ancestry feats | 255 | 141 | 114 do nothing |
| Class feats | 585 | 377 | about 200 |
| Subclass options | | every class has its options | 284 lines in `class-choices.ftl` |
| General and skill feats | 131 | 32 | 99 |
| Focus spells | 67 | the pipeline works | about 25 lines |

Each option: read it on Archives of Nethys, write its note in our own words, add its `grants`, take `TBA` out, and test it where it does more than change a stat.

**Ancestries and heritages**

- [ ] Lineage feats: Changeling, Nephilim, Aiuvarin, Dromaar, Dhampir, Dragonblood, Duskwalker, Oread and Beastkin give low-light vision and nothing else. Import their feats. Aiuvarin and Dromaar also need elf and orc feats opened to another ancestry.
- [ ] Human, Kitsune and Sprite have no working ancestry feat. Android, Azarketi and Fleshwarp have none, because theirs are pre-remaster.
- [ ] Heritages the game lacks, named by feats: kijimuna gnome, bakuwa and makari lizardfolk, dokkaebi goblin, skyborn tengu, windweb tripkee, leaf leshy. Import them or remove the feats.
- [ ] A changing sprite: Celestial Envoy, Empty Sky and Earthly Wilds Kitsune. Empty Sky Kitsune also waits for Kitsune Spell Familiarity.
- [ ] Ancestry actions still to do: Shame the Sin, Ratfolk Roll, Boulder Roll, Scamper, One-Toed Hop, Extinguish Light, Grasping Reach, Long-Nosed Form, Project Persona, Swamp Stealth, Razzle-Dazzle, Quick Stow.
- [ ] Ancestry reactions waiting on something: Bounce Boost (an ally's jump), Eat Fortune (undoing fortune and misfortune), Goblin Scuttle and Step Lively (a Step as a response), Rekindled Light (the Star Orb), Shadow Blending (darkness).
- [ ] Smaller parts: Skilled Human's expert at level 5 (a grant that waits for a level), Hillock Halfling's Treat Wounds snack, Frilled Lizardfolk's fright after a Stride, Dark Fields Kitsune's reaction, Jinxed Tengu, Fey-Touched Gnome's 10 minute swap, the gnome spells' tradition, Gourd Leshy, Snaptongue Tripkee, Draxie, Melixie, Shapewrought Fleshwarp, Shed Tail's Stride, Strix Vengeance's striking dice, Vomit Stomach's new save, Crunch and Vicious Incisors' traits, Stone Face, Unburdened Iron, Illusion Sense, Parthenogenic Hatchling, Explosive Savant, the sprites' spark attack, Multilingual beyond the first.
- [ ] Mothfolk: Light-Sipper, Antennae Sense showing what it found, Chitinous Nibbler eating cloth, paper and wood, and the +2 against ingested poisons.
- [ ] Languages from a heritage or a background.
- [ ] An ancestry with a flaw cannot take two free boosts instead, which the remaster allows.

**General and skill feats** (`.agent/port-scripts/general_feats.py`: add to `WORKING` and `NOTES`, then run it)

- [ ] First the ones other options hand out: Group Coercion, Ride, Combat Climber, Terrain Stalker, Quick Squeeze, Specialty Crafting, Steady Balance, Untrained Improvisation, Adopted Ancestry, Assurance, Shameless Request, Quick Disguise, Lengthy Diversion, Snare Crafting, Impressive Performance, Titan Wrestler, Hobnobber.
- [ ] Bon Mot, Dirty Trick and Fascinating Performance work only for the Swashbuckler style that grants them.
- [ ] Weapon Proficiency gives martial weapons only, not the advanced one a martial-trained character should get. Toughness and Fleet do not show in the builder's preview.
- [ ] 119 prerequisites are still text only (familiars, class features, an innovation, a focus pool, an age).
- [ ] Contract Negotiator and Ravening's Desperation, from other books, match no feat. Check the three backgrounds that name two feats and get both (Hermean Heritor, and those with Hefty Hauler or Diehard).

**Features several classes share**

- [ ] Strikes that add a maneuver: Sleek Reposition, Powerful Shove, Flurry of Maneuvers, Topple the Titans, Dastardly Dash, Leading Dance, Mug, Lunge with a maneuver, Wolf Stance's trip, living hair's trip, the wolf's Knockdown choice.
- [ ] Two Strikes as one: Paired Shots, Rebounding Toss, Split Shot, Devastating Spellstrike. Damage of two Strikes combined before resistance: Twin Takedown, Hunted Shot, Double Slice, Duo Dragon Kick, two ikon transcendences.
- [ ] Movement inside an action: Bashing Charge and Underhanded Assault (a path), Black Powder Boost, Tiger Stance's Step. Move Sudden Charge onto `closesFeet`: it still Strikes from 3 tiles away.
- [ ] Reactions that move: Defensive Swap, Exploit Blunder, Clever Gambit, Nimble Reprisal, Unimpeded Step, Divert Streamflow, Distant Waterbird's Poise, Intercept Attack's Step.
- [ ] New reaction triggers: forced movement (Blade Brake), misfortune (Turn Away Misfortune, Eat Fortune), a creature dying nearby (Portents of the Haruspex), a critical reaction Strike stopping the enemy (Disrupt Prey, Stand Still), a reaction Strike whose degree slows (Not So Fast). Notes first: Fake Out, Rune Ward, Divine Aegis.
- [ ] Reactions where the rules let the enemy choose always use its refusal (Iron Command, Glimpse of Redemption). Shield Block answers before lower-ranked damage reactions. NPCs never walk to avoid Reactive Strike. Reactive Strike, Shield Block and You're Next are still flags on `CFCombatOptionsComponent`.
- [ ] Drawing as part of an action: Brandishing Draw, Quick Bomber with a carried bomb, Call Implement, Call Wizardly Tools, Spirit Sheath.
- [ ] Parries and guards: Raise a Tome, Haft-Striker Stance, Phalanx Formation; the parry trait's +2 on Twin Parry and Extravagant Parry; Elegant Buckler's panache.
- [ ] Familiars: abilities picked each day (two, more from Enhanced Familiar and its Glyph and Undead versions); what each kind adds (Alchemical, Glyph, Undead, Spirit and Leshy Familiar, Familiar's Language, Scatter Swarm, Leshy Familiar Secrets, the Witch's patron familiar, the Shaman practice, Pet). A familiar that drops does not come back the next day. The Pet tab cannot pick a construct.
- [ ] Animal companions through feats: the Ranger's Animal Companion, Mature Animal Companion's statistics, Companion's Cry, Commander's Companion.
- [ ] Summoning: the other summon spells (Plant or Fungus, Elemental, Construct, Fey, Undead and the rest), a choice of creature per rank, Elemental Summons, Primal Evolution. A summoned creature can still be taken as a ghost role.
- [ ] Recall Knowledge inside other actions: the critical success bonuses, Combat Reading, Monster Warden, Observational Analysis's condition and +4, Strategic Assessment, Predictable, Breached Defenses. Lore skills that do not exist: Warfare, Undead, Esoteric, Bardic, Underworld. Recall Knowledge should pick its skill by the creature's traits.
- [ ] The start of a fight (`CFFightStartedEvent`, Strikes only so far): After You, Swaggering Initiative, Even the Odds, Favored Prey, Scout's Warning, Recognize Ambush, Moment of Clarity.
- [ ] Choices made each day: Oath of the Defender and of the Slayer, Favored Prey, Gadget Specialist, Munitions Crafter, Talisman Esoterica, the Animist's primary apparition, Flexible Studies' expert skill, Arcane Evolution's added spell. A new kind of daily pick needs a line in `CFDailyChoiceSystem.TakeBack`.
- [ ] Spellshapes left: Nonlethal Spell, Incriminating Spell, Elemental Defense, Knowledge of Shapes.
- [ ] Trap finding at master (+2, traps that need master), Seek the Hidden Glyphs. Haunt Ingenuity needs haunts.
- [ ] Options that need a game master, exploration or downtime: decide for each between a DM tool (`CFSceneSystem`), the world clock, or `TBA`. Glean Lore, That's Odd, the investigation feats and Pursue a Lead, Sacral Lord, Ritual Researcher, Undead Creator, Lie Detector, Animal Empathy, Plant Empathy, Zoophonic Communication.

**Class by class** (only what is left; shared features are in the list above)

- [ ] **Alchemist:** advanced alchemy (daily infused items, the formula book), mutagens and the Mutagenist, poisons and the Toxicologist's injury poison, Powerful Alchemy (no item has a save), Smoke Bomb, Healing Bomb, Alchemical Shot, Clotting Elixirs, Invigorating Elixir, Soothing Vials, Fermenting Liquors, Numbing Spice Exhalation, Alchemical Assessment, Efficient Alchemy, Alchemical Discoveries, Alchemical Familiar. Quick Alchemy asks for no toolkit or free hand.
- [ ] **Animist:** the 40 or so apparition spells that do not exist; apparition spells from a higher slot; changing the primary apparition on Refocus; Lurker, Shepherd, Speaker and Stalker teach nothing yet.
- [ ] **Barbarian:** the bear, cat and frog's second attack and traits, no weapons while raging; choosing each Rage whether to change the damage type; ghost touch; the Giant's weapon Bulk; Superstition's anathema; Shake It Off's sickened; Moment of Clarity; Oversized Throw; Bashing Charge.
- [ ] **Bard:** Uplifting Overture, Directed Audience, In Tune, Courageous Advance, the zoophonia muse, the Polymath's phantasmal minion, Multifarious Muse, Versatile Signature, Rallying Anthem's resistance.
- [ ] **Champion:** Blessed Armament's rune, the cause checked against the deity's side, Ongoing Selfishness, Security, Mercy for sickened, grabbed, paralyzed or fleeing, the oaths, Sanctified Soul.
- [ ] **Cleric:** Channel Smite, Restorative Strike, Divine Castigation (the Cleric's side is not recorded), Sacred Ground, Domain Acumen, Versatile Font's level 1 pick, Warpriest's Armor's later ranks, Whispering Quiet. The placeholder pantheon until the setting is written: edicts and anathema are not built.
- [ ] **Commander:** a folio and swapping tactics, a real Stride or Step for the squad, allies frightened when the banner is lost, Banner's Inspiration's new save, the banner on a companion's saddle.
- [ ] **Druid:** Anthropomorphic Shape, Storm Born (weather that conceals), the plant and fungus halves of summoning.
- [ ] **Exemplar:** transcendences for six ikons (Bands of Imprisonment, Horn of Plenty, Skybearer's Belt, Victor's Wreath, Pelt of the Beast, Shadow Sheath), Fetching Bangles' aura, AC against ranged only, Twin Stars, Hurl at the Horizon, Only the Worthy. Vow of Mortal Defiance should add its die to the first hit a round.
- [ ] **Fighter:** only the shared features.
- [ ] **Guardian:** Body Shield's resistance when hit anyway, Shoulder Check's critical failure. Not So Fast should slow by degree.
- [ ] **Gunslinger:** daily cleaning, capacity and repeating weapons, combination weapons for the Triggerbrand, Create a Diversion and Take Cover reloads, Into the Fray's Stride, Energy Shot's energy, Fake Out, Assisting Shot, Munitions Crafter, Running Reload.
- [ ] **Inventor:** the construct's second attack, Projectile Launcher, Manual Dexterity, Gadget Specialist (gadgets as items), Advanced Design, Peerless Inventor, Reconfigure. Haphazard Repair asks for no kit.
- [ ] **Investigator:** the skill stratagem, Certain Stratagem, Athletic Strategist, Takedown Expert's nonlethal Strikes, Alchemical Sciences, Forensic Acumen, No Cause for Alarm.
- [ ] **Magus:** choosing the spell in a Spellstrike, counting it as two attacks, Spellstrike with a ranged weapon or firearm, Arcane Cascade's damage type and spell resistance, Resurgent Maelstrom, Unfurling Brocade, Volatile Spark, the study feats (Distracting, Shattering and Expansive Spellstrike, Exploding Bullet, Starlit Eyes, Heaven-Earth Encompassing Sleeves), Booming Blast, Running Recharge, Steady Spellcasting.
- [ ] **Monk:** Inner Upheaval's and Elemental Fist's energy choice, Harmonize Self curing an affliction, the monk weapon trait (Monastic Weaponry and its stances), the 11 missing stances, parts of Crane, Dragon, Tiger, Wolf, Mountain, Cobra, Rushing Goat and Stumbling.
- [ ] **Necromancer:** Reach of the Dead, Death Speaker, Bone Speaker, Bony Barrage's second thrall, Dead Weight's slowed, Osteo Armaments falling apart when put down.
- [ ] **Oracle:** check the cursebound maximum against Player Core 2 page 129; Battle's weakness to spells, Bones hurt by both energies, Tempest's ranged penalty; Incendiary Aura; Life Link's shared damage; the rank 1 spells of four mysteries; Thousand Visions; Meddling Futures; Trance of Celerity.
- [ ] **Psychic:** telekinetic hand, message, distortion lens, Warp Space, Astral Tether, Telekinetic Rend's second burst, the rank 1 spells of three minds, Warp Step's teleport.
- [ ] **Ranger:** warden spells (Initiate Warden, Advanced Warden, Natural Conduit), being hard to track, Crossbow Ace, Running Reload.
- [ ] **Rogue:** Poison Weapon and its kin.
- [ ] **Runesmith:** Oljinex and Tilus invocations, most rune passives, the level 5 diacritics, etching on a creature, property rune formulas, Writing on the Wall, Rune-Singer's Performance for Crafting.
- [ ] **Sorcerer:** choosing between blood magic's two effects, Tentacular Limbs, Undeath's Blessing, other elements for Elemental, Hag's damage, gifts at levels 3 and 5, Anoint Ally, Blood Rising, Tap into Blood, the Divine, Occult and Primal Evolution feats.
- [ ] **Summoner:** the Fey's gift spells, the Swarm, the Elemental's element, the rest of Dragon, the Ooze's immunities, the second agile attack, Act Together, Share Senses, runes and gear on an eidolon, one body per type, Magical Understudy, Vibration Sense, Meld into Eidolon, link spells.
- [ ] **Swashbuckler:** panache from Reposition, Opportune Riposte's Disarm, Stylish Tricks' slots, Twirling Throw, Goading Feint, Cheaters Always Prosper, One for All, Antagonize.
- [ ] **Thaumaturge:** Exploit Vulnerability's check (mortal weakness, personal antithesis), esoterica, the Censer and Mirror, the Bell's and Lantern's missing parts, Ammunition Thaumaturgy, Paired Link, Dubious Knowledge.
- [ ] **Witch:** Phase Familiar, the gifts Flowing Script, Ongoing Misery, Stalking Night, Keen Senses, the lessons of the Elements and of Vengeance, greater and major lesson hexes, missing parts of five hexes, living hair's disarm and trip, Cauldron.
- [ ] **Wizard:** the curriculum slot, Spell Blending, Spell Substitution, Staff Nexus, the Universalist's extra Drains, Linked Focus, Spellbook Prodigy, Spell Protection Array, the bonded item as an object.
- [ ] **Archetypes:** the other 23 class dedications, and archetypes that are not classes (Medic, Sentinel). Class feat slots cannot take archetype feats. The sheet only shows the main casting entry.
- [ ] **Kineticist**, the one class left out.

### 1.4 Spells and magic

- [ ] **More spells.** Fill the catalog through rank 5. First the ones options name: Mending, Knock, Ghostly Weapon, Gentle Breeze, Safe Passage, Telekinetic Hand, Message, Illusory Disguise, Ghost Sound, Phantasmal Minion, Mindlink, Thoughtful Gift, and the Animist apparitions' list (Acid Grip, Aqueous Orb, Create Food, Enthrall, Hypnotize, Mist, Wall of Wind, Wall of Thorns and the rest).
- [ ] **Shapes the effect pipeline cannot do:** walls, teleports, illusions an NPC reacts to.
- [ ] **Auras that follow the caster for a minute:** Bless and Bane are one pulse.
- [ ] **Sustained spells that are still one cast:** Bless, Calm, Forbidding Ward, Figment, Prestidigitation (give each `sustained: true`).
- [ ] **Compare each spell with its text:** ranges, targets, damage and durations have not been checked (areas were). Teach `feature_scan.py` about Animal Form and Prestidigitation.
- [ ] **Focus spells missing:** the Champion's two-action versions, domains past our 21, Ranger warden spells, Summoner link spells. Missing parts: Lay on Hands and Touch of the Void on undead, Embodiment of Battle, River Carving Mountains, Trickster's Mirrors, Devouring Dark Form, Darkened Forest Form's bite, Gift of the Anemos, Crown of Prophets, Protect Companion, Boost Eidolon, Protector Tree's soaking.
- [ ] **Innate spells per day.** A ranked spell from `CFGrantSpell` is at will.
- [ ] **Counteracting** cannot end asleep, paralyzed, sickened, darkvision, resistances, quickened or slowed, and does not suppress magic items.
- [ ] **Battle forms:** the form's own damage bonus in place of Strength, more than one attack, frog, shark and snake, climb and swim Speeds, Athletics +9, a pest's skills, real sprites for each form.
- [ ] **Command, Figment, Sigil:** a commanded player only sees the order; Figment has no sound mode and no NPC reacts; Sigil cannot go on a creature or be hidden.
- [ ] **Rituals,** and learning a spell into a spellbook.
- [ ] **Scrolls, talismans, staves and wands** as items (Scroll Thaumaturgy, Striker's Scroll, Talisman Esoterica, the Wand implement, CP14's staves and ice bow, the Noble Branch's staves).

### 1.5 Items

- [ ] Worn and held magic items, and investing (limit 10). Only runes and the resurrection gem exist.
- [ ] Precious materials (cold iron, silver, adamantine) and the weaknesses they set off.
- [ ] Missing weapons: khopesh, mambele, advanced weapons, the monk trait, combination and capacity firearms, a one-handed ranged weapon. The flail and war flail have no art, formula or recipe.
- [ ] Alchemy: higher grades of each item, vials as a container, a bomb used in melee that breaks and splashes, bombs' larger splash on a critical hit.
- [ ] Adventuring gear with rules: rope, climbing kit, caltrops, and the items the premade heroes lack (scrolls, other toolkits, the gauntlet, dread ampoule, acid flasks, bowling stones, a commander's banner as an item).
- [ ] Snares: Snare Setter and Snare Genius on `CFTrapLayerSystem`.
- [ ] Bulk: coins weigh nothing (1,000 are 1 Bulk), a stack counts as one item, loose arrows weigh nothing, a worn backpack's first 2 Bulk are not free. A stock `Ginormous` item with no `CFBulk` counts 3.
- [ ] Treasure by level outside generated sites.

### 1.6 Monsters and hazards

- [ ] **Monster chunk 3:** hydra, werewolf, ore crab, the mole, fungus creatures, slimes and the other CP14 monster sprites, each on the nearest Monster Core stat block.
- [ ] **Monster chunk 4:** orcs, goblin commando, hobgoblin archer, kobold scout, bandits, and the casters (goblin pyro, war chanter, kobold cavern mage). Casting works (GOAP turns); no monster has spells to cast yet.
- [ ] **Abilities still missing:** Mauler, charges and rushes, regeneration's "cannot die while active", Zombie Bite, the ghoul's Consume Flesh, Ghoul Whispers and Swift Leap, the viper's Coil, Worry, the shadow's light vulnerability and doubled resistance, Draconic Frenzy, Twisting Tail, Screeching Advance, Goblin Scuttle. A monster threatens with its body's reach, not its longest attack. A web and a tongue cannot be cut.
- [ ] **No monster burrows, climbs or swims.** The giant centipede has no art; the black bear is only in the legacy bestiary.
- [ ] **Swarms and troops.**
- [ ] **Complex hazards with routines, resetting traps, area traps, haunts.**

### 1.7 Encounters

- [ ] Every Adventurer starts in the `Adventurers` party, so a crew of 4 on a server of 10 is built for 10. A crew in a party of its own is built right.
- [ ] Fixed groups placed by `CFEncounterSpawner` on hand-made maps (`GhoulAndItsDead`, `SkeletalPatrol`) have no budget.
- [ ] The castle's planet below builds each crypt floor one level harder for a party of four, unpaced (the user kept it so). Revisit if it kills parties.

### 1.8 Modes of play

- [ ] NPC attitudes and the influence rules. The kobold tribe's parley is the only piece.
- [ ] Exploration activities: decide what is left of Search, Scout, Avoid Notice and Defend.
- [ ] Downtime (see 1.2) and retraining.

## Part 2: The game around the rules

### 2.1 World, adventures and quests

- [ ] Place on the Sky Castle in `mapping`: a Phylactery, docks on the quays and saved airships, the Villain's own spawn point, a quest board.
- [ ] The berths' ships did not appear in a played round, though `CFSkyCastleTest` moors them. Look for `Airship berth` in the server log.
- [ ] Sky asteroids, and building a site on a map that is not a planet.
- [ ] Generated sites: hand-mapped rooms (`CFDungeonPrefab`, `CFCryptPrefab`), monsters following between floors, sealing the core until the last fight falls, forks on the ground in a mega dungeon, more bosses. The room dresser can block a small room's only doorway with a bed. The catalog's 5×3 and 3×3 room blocks never fit; the `Stairwell` room kind is in no building; procedural ladders rarely come up.
- [ ] The planet below: monsters outside sites, a sign of a region's level. The ring borders and site mix are guesses. Its ground's roof grows with every region players change; past about 150 changed regions it would be too large to send.
- [ ] Quests: chosen by party level, expiring, an open one swapped; a lost parcel handed over again; things left behind when a quest is given up; the ward cannot be repaired; an escorted person who falls is not carried.
- [ ] Airships: a cooldown, sound and animation for climbing; where a landing hull would come down; a ship coming home arrives on the island's level whatever it left from; the level arrows show on stock shuttle consoles too.
- [ ] Docks: an opening animation, a recipe, bolts.
- [ ] Floors that break: progress shown, planks dropped, GOAP knowing a hole is dangerous, one tile at a time per player, stone floors.

### 2.2 Crafting, economy and CP14

- [ ] **Fishing.** Use RMC-14's cast, wait for a bite and reel-in loop for casual downtime fishing.

- [ ] Workbenches: batches of consumables, repairing items, reverse-engineering formulas, structures still on the stock construction menu. Tanner, cooking and furnace bench views. CP14's 68 unported recipe results (clothing, bags, vials, other crossbolts, keys and lock items, the pipe, the wrench), so the Clothing, Bags and Alchemy handbooks teach little.
- [ ] Cosmetic pieces: weapon slots (guard, grip, inlay) wait for art drawn for our sprites; pieces in the lobby shop; materials and Battlezoo parts (a design of their own, since they change numbers).
- [ ] Locks: portable lock items, repairing a broken toolkit, improvised picks.
- [ ] Prices for what the trade goods compendium does not cover (mithril, scrap, dyes, shards, dirt, compost, wheat, floor tiles, carpet, tableware, books: the list is in `trade_prices.py`). Coins as monster loot.
- [ ] Food: an apple tree, sandwiches, bread burning, a furnace cooking unlike a bonfire, monster toxins, pipes, chromium jelly.
- [ ] Monster parts: merged stacks drift in worth; humanoids give generic parts; Battlezoo refining and imbuing; crafting parts into gear.
- [ ] Gathering: tools of their own (woodcutter's axe, pickaxe), dirt and snow walls with a shovel, progress shown.
- [ ] A merchant's prices are not on the counter.

### 2.3 Characters, parties and companions

- [ ] Parties: handing over leadership, disbanding, a key for the menu, Hit Points on a card, your own PvP on the HUD. A helpful effect that reads `!CanHarm` counts every player with PvP off as an ally.
- [ ] Befriending a monster: `JoinWith` exists, nothing calls it, and its brain keeps its own goals.
- [ ] A Villain can be invited and can invite. The Villain is a job, not a stock antagonist (no preference, mind role or round-end summary).
- [ ] Companions: a recalled one ignores enemies on the way back; its place behind the master only follows walking; one with a player in it gets nothing from pointing; a way to hire the cleric companion; a pet's gear spawns again after a long rest; the harness has no slot.
- [ ] Long rest leaves conditions, Battle Medicine immunity and other daily limits alone.
- [ ] Resurrection Gem: the week's +1 and afterlife change on a critical success, its heightened versions, the gem in the lobby shop.
- [ ] Phylactery: an organ a feat swapped stays swapped after a reset; no admin command for vaults; two servers on one database could race.
- [ ] Languages: one line in another language by a chat prefix, languages understood but not spoken, translators, radio (it hears the real words).
- [ ] Drop the wallet too when an SSD body is released.

### 2.4 Interface

- [ ] Common tab icons are stock placeholders (Grapple, Feint, Aid, Recall Knowledge). Throw, Stride, Reposition and Sneak have no button.
- [ ] Deck section widths are saved for the deck, not per character. Custom / Passives only holds the hotbar. The keys follow the chosen tab while the deck is shut.
- [ ] A visible raised shield (the riot shield has no raised sprite).
- [ ] Sprites: the longbow and shortbow share one bow; the sling has no sprite or ammunition of its own; only the spear flies point first (the dagger, hatchet, light hammer and dart need a `ThrowingAngle`); a spear bounces off walls.
- [ ] Areas that draw nothing on the floor: the two bombs' splash, Heal and Harm's emanation, Directed Channel's cone (`CFAreaFill` on a mode).
- [ ] Starlight's lighting and screen effects (tonemap, bloom, vignette, light bounce, colour grading, graphics presets), run once on the top z-level pass. Pinned windows and key badges on the top bar.
- [ ] Guidebook: art for class cards, a list of monsters.
- [ ] A door frame left by a mirrored door is the plain one.

### 2.5 AI

- [ ] Monsters choosing spells (`goap-weights.md`): aimed areas, conditions, persistent damage, immunities, friendly fire, moving to cover before casting.
- [ ] Influence layers: nothing paints `Threat`; spells and doors make no noise; the `Light` layer; scent crossing to a linked level; a debug overlay for layers and behaviours.
- [ ] Scent: older or fainter trails for trackers, Cover Tracks lowering intensity, following a trail through a door (`FollowScent` never opens one), `Investigate` never Seeking.
- [ ] Levels: monsters using ladders and holes, corner stairs as ways, a companion climbing down a ladder without falling.
- [ ] Fleeing: a routed creature that can still see its enemy never hides; the trapper flees past its warriors and not toward its traps.
- [ ] Obstacles: swings at obstacles ignore `discipline`; a kobold alone gives up on glass; the locked door is reached 33 runs in 40 (`ai-testing.md`).
- [ ] Encounters: group memory lives on the spawner; `CFEncounterSpawner` shows to players (it should show to aghosts and DMs only); `Shoot` is not weighed against the multiple attack penalty; a ghost leader cannot call its warriors back; the trapper does not pick its crossbow up again.
- [ ] NPCs that cannot stand crawl away. NPCs avoid known traps through `Threat`.
- [ ] Tribes: tribute handed or thrown, sleeping in beds, a cook moving cookers, cleaning burnt dishes, gathering plates, builders building more than seedbeds, a cave camp's plants needing light, building a fire where there is none.
- [ ] The feelers and safety circle do not see empty tiles at a bridge's edge.
- [ ] Performance: a purpose-built AI test map, the stress test on an open map, more steering speedups (`ai-testing.md`), spreading a large flow field over ticks.
- [ ] Remove the GOAP decision log once the AI has settled (`goap.md` lists the steps). Stock `NpcFactionMember` and the stock melee loop stay for stock mobs.

## Part 3: Rule shortcuts to fix when the system is next touched

- [ ] Reposition moves up to 10 feet; the rule is 5, or 10 on a critical success.
- [ ] Aid's critical success is always +2; increase it at master.
- [ ] Treat Wounds always takes the highest DC the healer can; the rule lets them choose.
- [ ] Shove's Stride after the target is not automatic; dropping a weapon to take a plain failure on a critical failure is not offered; Disarm's -2 applies to all the target's attacks.
- [ ] Trip, Shove and Disarm with an agile weapon are not agile.
- [ ] A bonus against a trait on attacks and AC reads the creature's traits only, not the weapon's or spell's.
- [ ] `CFDcSource.Item` needs an item level.
- [ ] Ask the Bones is a Recall Knowledge bonus, not a reroll.

Code housekeeping, also when next touched:

- [ ] Pets' damage types are strings (`CFPetPrototype.Damage`); spells and weapons use `ProtoId<CFDamageTypePrototype>`.
- [ ] 16 `_CF` systems subscribe in `Initialize()` instead of with attributes. Convert one at a time.
- [ ] The port scripts `world.py` and `finish.py` stop at a guard, since items were sorted into Pathfinder categories; `lint.sh` has a hard-coded path. Fix them before running them again.
- [ ] Check the Battlezoo Bestiary credit (© 2022 Roll For Combat, or © 2021 Skyscraper Studios on Archives of Nethys) against the edition the harvest values come from. Keep Kris's (trade goods) and eshhhed's (z-levels) permissions in writing.
- [ ] The YAML linter reports about 260 errors, nearly all stock `GuideHelp` naming deleted guides; `CFMobShadow` has a null `damageType`; `scent.yml` sets `icon` and `iconOn` on `Action`.

## Known bugs

Tests that fail now and then. A `Skipped` with "Test was dirty-disposed" is a failure (`ss14rules.md`).

- `CFEffectPipelineTest.WillSaveAppliesConditionByDegree` always fails: it expects the legacy Fear (frightened 2 on a critical failure); the remaster's is 3. Update the test.
- `CFOutdoorsTest.RainWatersExposedCrops` failed every run on 18 December 2026, alone too: after 31 seconds of rain the crop holds no water.
- `CFQuestVoyageSpotTest.EveryKindOfWorldPlacesItsQuestsOnKeptGround("PinewoodRidges")` fails about one run in two: its dire wolves move while the world builds.
- `CFLevelUpTest.ACasterFillsTheSlotsItsLevelBrings` once failed beside other level-up tests: two wrote the same report file at once.
- `CFGOAPObstacleTest.PatienceDependsOnThePersonality` fails about half the time: the mob's `Obstacle` is another entity, or null.
- `CFGOAPEncounterTest.ItChoosesToFlankThenRunsThenHides` fails about one run in two: the planner picks `Close` before `TakeFlank`.
- `CFGOAPSocietyTest.AHungryTribeHuntsAPigAndEatsIt` fails about half the time: the pig is killed, but the tribe does not find the carcass as food.
- `ItBreaksGlassAndClimbsThroughTheFrame` and `CFHazardTest.SteppingOnItSetsItOff` fail now and then in full runs; the messages were not caught.
- `CFBarbarianTest.ADragonsRageDamageIsItsOwnType` fails about 1 run in 8 with its class.
- `CFMonsterGhostRoleTest.DeadMonsterLeavesTheMenu` failed once in a run of 555.
- `CFNecromancerTest.MasteryHurtsEnemiesAndInvertHarmHealsAllies` failed once in a full run.
- The outcome of a roll can still change `CFExemplarTest.RingingChallengeHurtsAround` (1 in 2), `CFCriticalSpecializationTest.ACriticalStrikeAppliesIt`, and `CFSummonerTest.RangedCombatantShootsFromAfar`. Fix by forcing the roll.
- `CFProneTest.NpcWithNoRoomKeepsTryingToStand` and `NpcStandsOnceItHasAnAction`: a stand-up attempt touches a mob being deleted. Left alone; only stock NPCs.
- Stock `ConstructionPrototypeTest.ConstructionComponentValid` fails: every `CFCraneBarrel*` names a node `CFWoodenBarrel` its graph lacks. Stock `MaterialArbitrageTest.NoMaterialArbitrage` fails on a construction graph node that cannot be reached.

## Decided

Standing decisions, so they are not asked again.

- The lobby builds level 1; later levels are picked in play on the Level Up tab.
- Unfinished options are marked `TBA` in the builder, not hidden.
- A spell with options (action count, mode, energy) asks on the action wheel (`CFModeChoice`).
- Sustained spells keep themselves going for a minute with no input; only Dispel Magic ends one early.
- Reactions are automatic and only fire when they change the outcome.
- Flying is over open sky, chasms and holes; open sky is a fall into the void.
- PF2e imports stop at level 10, including spell ranks through 5. Use a plain white placeholder when no suitable art exists.
- Burrowing is a same-level sprite effect. Swimming uses RMC-14 and Trieste-Port-14 as references. Check reuse terms on individual files and assets.
- Fishing is a downtime activity with no Pathfinder checks, rolls, XP or feat requirements.
- Z-levels are CrystallEdge's, with eshhhed's permission for that code alone.
- Deities are our own pantheon; speaking to a god is stock prayer.
- Languages matter, for roleplay.
- An action used in a fight with no stock input gets a key (`CFKeyFunctions`); everything else is a right-click verb or on the wheel. Stock keys are not rebound.
- Encounters follow GM Core's budgets. A voyage is paced to its core: severe in a standard dungeon, extreme in a mega dungeon's lair. At party level 2 or lower nothing above + 2. A quarter of rooms are quiet. Party size is the party's members. (19 December 2026)

## Working notes

- Every step ends with a full build (`dotnet build -c Tools`, errors only) and the targeted tests.
- AI never cheats with omniscience: tracking uses sight, the influence maps, last known positions and nodes only.
- Before subscribing a component and event pair, check `ss14rules.md`.
- Imported CP14 code keeps its logic but takes CF names, namespaces and `_CF` folders, with a CP14 credit where a file is mostly theirs.
- Things marked "check before trusting" in the history: weapon stats beyond the confirmed ones, lock grades and Force Open DCs, the Alcohol affliction, ring keys, gold prices.
