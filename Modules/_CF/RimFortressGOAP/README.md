# Optional camp routines

The default build includes this server module. To try it, search the admin spawn menu for **friendly commoner camp spawner** (`CFEncounterSpawnerCommonerCamp`). Place one in the center of a clear 5×5 patch of floor and stay nearby in a living character. Four friendly travelers arrive with a lit fire, a bed, a frying pan and a pantry stocked with cabbage and plates. The leader arrives tired so you can watch a nap during your first visit.

The same routines work at an existing `KoboldTribe`. Place `CFEncounterSpawnerKoboldTribe` near a fire, food stores and beds. The usual tribe supplies include cookware. Provide ingredients in a chest for the cook. A standalone kobold, a dungeon encounter or a character controlled by a player receives no camp commands.

## What runs

- `Systems` uses CarpFinder's living-player check. The default range is 60 feet (12 tiles) horizontally, on the same level or one connected level up or down. Leaving range ends the optional activities on the next think. The tribe's normal `AlwaysAwake` setting governs the rest of its simulation.
- `Needs` tracks rest while a player is nearby. A fresh member starts at 60–100 and spends one point every four seconds. At 20 it can take a nap. Hunger and thirst come from the existing satiation system. Social time uses the tribe's existing chat schedule.
- `Search`, `Pathfinding` and `Steering` find a free bed, choose a walkable spot and use the game's existing navigation. Sleeping beside the bed avoids triggering a character long rest. If no bed is accessible within eight seconds the kobold rests on the floor. Rest recovers six points per second up to a randomly chosen target of 70–90. Interruptions release the bed. The module never forces a wake-up through magical sleep.
- `Engagements` reserves a pair. `Actions/Conversation` waits for acceptance and coordinates three alternating lines from `Actions/Chat`. An interrupted exchange releases both participants. Assigned dialogue and normal social errands remain available.
- `Actions/Cooking` gives a cook's kitchen work priority over collecting more supplies. It uses the tribe's own `KeepNest` step for fuel, water, ingredients, heat and serving. Recipes, stock, tools and claims all belong to CarpFinder.
- `Commands` dispatches the two camp wait actions. The ordinary planner still chooses goals and interrupts them for danger, orders or more urgent needs. There is no separate AI update loop.

## Build or remove

Run these commands from the game repository root.

```powershell
dotnet build SpaceStation14.slnx -c Release
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Release --no-build --filter "FullyQualifiedName~Tests.CF.GOAP.CFCampTest"
dotnet build SpaceStation14.slnx -c Release -p:EnableRimFortressGOAP=false
```

The last command leaves the module and its tests out of that build. Pass the property to every build or packaging command that recompiles the game. A build flag leaves the source files in your checkout.

To remove the adaptations from a fork, delete `Modules/_CF/RimFortressGOAP/` and rebuild from clean output. Both project imports check for the props file. You may also remove the two conditional imports and the unused CarpFinder definitions in `Resources/Prototypes/_CF/GOAP/camp.yml` and `Resources/Locale/en-US/_CF/goap/camp.ftl`. Keep the main GOAP, encounter and society directories. Check the separate code and asset licences before distributing the rest of the game.

## Source and licence

The four files below adapt [RimFortress at 1e8458a](https://github.com/RimFortress/rim-fortress-14/tree/1e8458a98e22d6de77fad44fd16fc40b6b10bf82), © 2025 poeMota. Each carries the full [MIT License with Commons Clause v1.0](LICENSE_RIMFORTRESS.TXT). The server also embeds the notice as `CarpFinder.GOAP.LICENSE_RIMFORTRESS.TXT`. Include the notice with distributions containing these adaptations. The Commons Clause restricts “Sell” as defined there, including certain paid services. See the [upstream licence scope](https://github.com/RimFortress/rim-fortress-14/blob/1e8458a98e22d6de77fad44fd16fc40b6b10bf82/LICENSE.TXT).

| Adaptation in Server | RimFortress source | CarpFinder changes |
| --- | --- | --- |
| `Actions/Sleeping/CFCampSystem.Sleeping.cs` | `Content.Server/_RF/NPC/GOAP/Actions/Sleeping/{Sleep,WakeUp}.cs` and `Resources/Prototypes/_RF/NPCs/GOAP/Needs/sleep.yml` | Track sleep ownership, claim a nearby bed and use a bounded nap |
| `Actions/Chat/CFCampSystem.Chat.cs` | `Content.Server/_RF/NPC/GOAP/Actions/Chat/SayKey.cs` | Speak localized script lines with radio prefixes disabled |
| `Actions/Conversation/CFCampSystem.Conversation.cs` | `Content.Server/_RF/NPC/GOAP/Actions/Conversation/{StartConversation,AcceptConversation,Conversation}.cs` | Coordinate two actors using native planner steps and deadlines |
| `Needs/CFCampSystem.Needs.cs` | `Content.Shared/_RF/Needs/Systems/ModifyNeedOnSleepSystem.cs` and `Resources/Prototypes/_RF/NPCs/GOAP/Needs/sleep.yml` | Apply a bounded rest modifier during perception updates |

The other files, tests, planner definitions and dialogue are CarpFinder code and text under the [project MIT licence](../../../LICENSE.TXT).
