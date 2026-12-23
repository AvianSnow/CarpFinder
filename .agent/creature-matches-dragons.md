# Dragon sprite matches for Pathfinder 2e

## Source audit

The local crystall-punk-14 checkout defines `CP14BoneDragon` in `Resources/Prototypes/_CP14/Entities/Structures/Decorations/bone_remains.yml`. It is skeletal scenery used by the BoneDragon reward in `Procedural/Demiplane/Modifiers/Reward/bones.yml`. It has no living stat block to import. The stock `MobDragon` in `Resources/Prototypes/Entities/Mobs/Player/dragon.yml` is the SS14 space dragon, with rifts and a separate antagonist role. Neither provides an elemental dragon family.

CarpFinder already stores eight elemental sprite sets in `Resources/Textures/_CF/Mobs/Creatures/Dragon/`. Each RSI credits crookielv and lists [ICLA](https://wiki.imperialspace.net/icla). The names below refer to these local art files. There is no evidence in this CP14 checkout for assigning them CP14 IDs or importing CP14 combat numbers.

## Large sprites

The 96 ? 96 sprites show four legs, wings and a tail. The legacy Bestiary young dragons fit that build and supply the matching breath type. The color of the acid and lightning sprites differs from the published color names. The word ?young? here names a published age category, not a hatchling.

| Sprite | Published match | Breath | Decision |
|---|---|---|---|
| `icedragon.rsi` | [Young white dragon](https://pathfinder2e.org/browse/creatures/young-white-dragon.html), level 6 | Cold, 30-foot cone | Playable as `CFMobYoungWhiteDragon` in `SnowBeasts`. |
| `aciddragon.rsi` | [Young black dragon](https://pathfinder2e.org/browse/creatures/young-black-dragon.html), level 7 | Acid, 60-foot line | Suitable for a swamp encounter. Its green scales could be confused with a poison dragon. |
| `thunderdragon.rsi` | [Young blue dragon](https://pathfinder2e.org/browse/creatures/young-blue-dragon.html), level 9 | Electricity, 80-foot line | Suitable if thunder means lightning. There is no evidence for sonic damage in the sprite metadata. |
| `firedragon.rsi` | [Young red dragon](https://pathfinder2e.org/browse/creatures/young-red-dragon.html), level 10 | Fire, 40-foot cone | Suitable for a high-level lair. |

The white dragon has the lowest encounter level of the four. The existing Frenzy supports its two claws and tail. The dragon trades the horned dragon's Twisting Tail reaction for Freezing Blood. [Frightful Presence](https://conjurvtt.com/codex/creature-ability/17) uses a separate immunity interval for each dragon. Snow uses the existing terrain reduction and balance rules. Full ice traversal, Snow Vision, Shape Ice, Ground Slam and optional spellcasting remain outside this implementation.

## Small sprites

The four 48 ? 48 sprites share the same four-legged, winged hatchling silhouette. No matching published hatchling block was identified for these four elements. Avoid assigning the level 6?10 numbers above to a small creature.

| Sprite | Closest comparison | Decision |
|---|---|---|
| `babyacid.rsi` | [River drake](https://pathdb.net/creature/river-drake) | No direct fit. The drake is amphibious and lacks forelegs. |
| `babyfire.rsi` | [Flame drake](https://gazette.ashforgestudio.com/pf2e/monster/flame-drake) | No direct fit. The fire matches, but the anatomy and size differ. |
| `babyice.rsi` | [Frost drake](https://sessionzerolabs.com/srd/pf2e/monsters/frost-drake) | No direct fit. A level 7 drake would be stronger than the larger white dragon. |
| `babythunder.rsi` | [Faerie dragon](https://pathfinder2e.org/browse/creatures/faerie-dragon.html) | No direct fit. A small winged dragon with euphoric gas would lose the lightning theme. |

The local `horned_dragon.rsi` is already assigned to the [Beginner Box juvenile horned dragon](https://app.demiplane.com/nexus/pathfinder2e/creatures/juvenile-horned-dragon-bb-rm). Its poison breath and horns belong to that encounter.
