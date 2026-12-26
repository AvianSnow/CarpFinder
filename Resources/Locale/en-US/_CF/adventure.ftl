cf-adventure-opening = The rift begins to open...
cf-adventure-failed = The rift closes again.

## Airship navigator
cf-airship-window-title = Airship navigator
cf-airship-window-random = Random
cf-airship-window-player-made = Player made
cf-airship-window-level = Level {$level}
cf-airship-window-set-course = Set course
cf-airship-window-return = Return home
cf-airship-window-empty = No adventures match.
cf-airship-sort-level-up = Level: low to high
cf-airship-sort-level-down = Level: high to low
cf-airship-sort-name = Name
cf-airship-filter-all-levels = All levels
cf-airship-entry = [bold]{$name}[/bold]: {$description}
cf-airship-entry-level = Level {$level} · {$kind}
cf-airship-kind-random = Random generated
cf-airship-kind-player-made = Player made
cf-airship-return-in = The airship leaves for home in {$time}.
cf-airship-core-in = Break the dungeon core within {$time}.
cf-airship-core-limit = You have {$minutes} {$minutes ->
    [one] minute
   *[other] minutes
} to find the dungeon core and break it.
cf-airship-core-limit-left = {$minutes} {$minutes ->
    [one] minute
   *[other] minutes
} left to break the dungeon core.
cf-airship-core-limit-over = Time is up. The airship takes everyone home.
cf-airship-all-fallen = Every hero has fallen. The airship carries them home.
cf-airship-return-countdown = The dungeon core is broken! The airship leaves for home in {$minutes} {$minutes ->
    [one] minute
   *[other] minutes
}.
cf-dungeon-core-broken = The dungeon core shatters!
cf-airship-voyage = {$voyage ->
    [Preparing] Charting a course to {$adventure}...
    [Outbound] Jumping to {$adventure}.
    [Landed] Arrived at {$adventure}.
    [Returning] Jumping home.
   *[other] At home, ready to set out.
}
cf-airship-busy = The airship is already on a voyage.
cf-airship-no-ship = This navigator is not aboard an airship.
cf-airship-not-landed = The airship has not arrived anywhere.
cf-airship-cannot-return = The airship cannot jump home right now.
cf-airship-failed = No course could be charted. Try again.

## Planets
cf-planet-meadow = Verdant meadow
cf-planet-tundra = Frozen tundra
cf-planet-badlands = Sandstone badlands

## Adventures
cf-adventure-overgrown-hollow = Overgrown Hollow
cf-adventure-overgrown-hollow-desc = A cave under a quiet meadow, where rats and worse have made their nests.
cf-adventure-meadow-warren = Meadow Warren
cf-adventure-meadow-warren-desc = Burrows beneath the grass, and something has been dragging livestock into them.
cf-adventure-frostbitten-den = Frostbitten Den
cf-adventure-frostbitten-den-desc = A den in the ice, where hungry beasts wait out the cold.
cf-adventure-icebound-caverns = Icebound Caverns
cf-adventure-icebound-caverns-desc = Deep frozen tunnels. Nobody who went in this winter has come back out.
cf-adventure-sunscorched-pit = Sunscorched Pit
cf-adventure-sunscorched-pit-desc = A pit in the baking badlands, guarded by the strongest things in the waste.
cf-adventure-goblin-cellars = Goblin Cellars
cf-adventure-goblin-cellars-desc = Old cellars under a ruined farmstead, full of goblins and the things they stole.
cf-adventure-hobgoblin-hold = Hobgoblin Hold
cf-adventure-hobgoblin-hold-desc = A walled hold of rooms and passages in the badlands, kept by hobgoblin soldiers.
cf-adventure-barrow-of-the-nameless = Barrow of the Nameless
cf-adventure-barrow-of-the-nameless-desc = A barrow whose names have worn away. Something down there still keeps the tombs.
cf-adventure-frozen-ossuary = Frozen Ossuary
cf-adventure-frozen-ossuary-desc = A crypt sealed under the ice, where the dead have stopped resting.
cf-adventure-abandoned-hamlet = Abandoned Hamlet
cf-adventure-abandoned-hamlet-desc = A handful of houses round a dry well, empty of people for years. Not empty.
cf-adventure-snowbound-village = Snowbound Village
cf-adventure-snowbound-village-desc = A village the winter took. Its doors hang open, and something keeps house there now.
cf-adventure-wolfwood = Wolfwood
cf-adventure-wolfwood-desc = Old woods cut by earth ridges, where the wolves hunt and goblins camp.
cf-adventure-pinewood-ridges = Pinewood Ridges
cf-adventure-pinewood-ridges-desc = Snowbound pines and cliffs, and something big that keeps to the clearings.
cf-adventure-dragons-descent = Dragon's Descent
cf-adventure-dragons-descent-desc = Through a dead village and the woods behind it, down an old mine into the caves, and into the crypt they broke into. A dragon sleeps at the bottom of it all.
cf-adventure-dragon-run = Dragon Run
cf-adventure-dragon-run-desc = You try to run away from a dragon.
cf-adventure-dragon-dungeon = Dragon Dungeon
cf-adventure-dragon-dungeon-desc = You are trapped in a dungeon with a dragon.

## Building an adventure site as a floating ruin (cf_saveruin)
cmd-cf_saveruin-desc = Builds an adventure site as a floating sky ruin and saves the grid to user data.
cmd-cf_saveruin-help = Usage: cf_saveruin <site> <party level> <seed> <file>, such as cf_saveruin SkyRuinCrypt 2 7 /sky_crypt.yml
cmd-cf_saveruin-unknown = There is no adventure site called { $site }.
cmd-cf_saveruin-building = Building { $site } as a ruin...
cmd-cf_saveruin-failed = { $site } could not be built or saved as a ruin. Try another seed.
cmd-cf_saveruin-done = Saved the ruin to { $path } in user data. Copy it to Resources/Maps/_CF/Ruins/ to use it.
cmd-cf_saveruin-site = Adventure site
cmd-cf_saveruin-level = Party level the encounters are for
cmd-cf_saveruin-seed = Seed
cmd-cf_saveruin-file = File in user data

cf-airship-yard-window-title = Airship yard
cf-airship-yard-window-call = Call
cf-airship-yard-called = The {$ship} comes alongside.
cf-airship-yard-has-ship = You already have an airship from the yard.
cf-airship-yard-no-room = There is no room in the sky near here.
cf-airship-yard-no-ground = This console stands on no ground.
cf-airship-small = small airship
cf-airship-small-desc = A light ship for one company: a helm, a navigator and room for a few crates.
cf-airship-test = old airship
cf-airship-test-desc = The first airship built, larger and plainer.

cf-helm-level-header = Level
cf-helm-speed-header = Speed
cf-helm-up = ▲
cf-helm-down = ▼
cf-helm-up-tooltip = Hold to rise. Release to settle on the current level.
cf-helm-down-tooltip = Hold to descend. Release to settle on the current level.
cf-helm-level = Level {$level} of {$levels}
cf-helm-no-levels = No levels here
cf-helm-rising = Rising...
cf-helm-sinking = Sinking...
cf-helm-speed-docking = Docking
cf-helm-speed-cruise = Cruise
cf-helm-speed-full = Full
cf-helm-speed-docking-tooltip = Slow, for coming alongside a quay or another ship.
cf-helm-speed-cruise-tooltip = Ordinary flying.
cf-helm-speed-full-tooltip = As fast as the airship can go.
cf-airship-level-none-up = Can't go up.
cf-airship-level-none-down = Can't go down.
cf-airship-outside-world = Nothing below but cloud.
cf-airship-level-docked = Undock first.
cf-airship-level-blocked-up = Something is in the way above.
cf-airship-level-blocked-down = Something is in the way below.
cf-airship-level-rising = The airship begins to rise.
cf-airship-level-sinking = The airship begins to sink.
cf-helm-land = Land
cf-helm-take-off = Take off
cf-helm-land-tooltip = Set the airship down on the ground below, however far down it is.
cf-helm-take-off-tooltip = Lift the airship off the ground, up above the hills and trees.
cf-airship-land-no-ground = There is no ground below to land on.
cf-airship-land-landed = The airship is already on the ground.
cf-airship-land-not-landed = The airship is not on the ground.
cf-airship-land-hole = There is no solid ground under the whole hull here.
cf-airship-land-way-down = The hull would cover stairs, a slope or a ladder below.

# The planet below the Sky Castle (CFPlanetBelowSystem).
cf-planet-below-sky = Open sky
cf-planet-below-deep = Deep earth
cf-planet-below-surface = The planet below
