cf-alchemy-drink-invalid = That cannot drink this.
cf-alchemy-heal-self = You drink the {$item} and regain {$amount} Hit Points.
cf-alchemy-heal-other = {$user} gives {$target} the {$item} — {$amount} Hit Points restored.
cf-alchemy-smash-heal = The potion breaks over them: {$amount} Hit Points restored.
cf-alchemy-puddle-roll = Soaks up the potion underfoot: {$amount} Hit Points restored.
cf-alchemy-puddle-drink = Laps up the potion: {$amount} Hit Points restored.
cf-alchemy-puddle-drink-verb = Drink

# Brewing: the cauldron, the mortar and the vial (CFCauldronSystem, CFRefiningSystem, CFBottlingSystem).
cf-brew-done = The brew settles into { $result }.
cf-brew-mishap = The mix bursts!
cf-brew-full = It is too full to boil the rest down.
cf-brew-examine-bubbling = It is bubbling away over the heat.
cf-brew-examine-cold = What is in it is waiting for heat.
cf-refine-examine = Ground in a mortar or boiled in a cauldron, it gives { $yields }.
cf-refine-yield = { $amount }u { $reagent }
cf-refine-done = You grind the { $item } down to its essences.
cf-refine-full = There is no room in the mortar. Pour it out first.
cf-vial-too-little = No finished brew here comes to { $amount } units.

cf-book-alchemy =
    {"["}head=2]On brewing[/head]
    Boil herbs or the parts of beasts in a cauldron over a fire, or grind them in a mortar, and they give up their essences. Brought together in the right parts, essences become a brew. Fifteen units fill a vial.
    Any vessel will do, and so will the floor, but only a cauldron is steady: elsewhere a third is spoiled, and some mixes burst.

    {"["}head=3]Herbs[/head]
    Blood rose: 4 pyro extract, 2 sulfur.
    Fly agaric: 4 poison, 1 carbon.
    Chromium slime: 3 aether catalyst, 10 acid.
    Lumishroom: 5 shadow suspension, 3 phosphorus.
    Blue amanita: 4 cryo extract, 1 hydrogen.
    Yellow dayflin: 2 stone suspension, 1 sulfur.
    Air lily: 4 voltaic salts, 1 hydrogen.
    Silver needle: 4 vital essence, 2 mercury.
    Sage: 3 vital essence, 1 ethanol.

    {"["}head=3]Brews, in parts[/head]
    {"["}bold]Minor healing brew[/bold]: 4 vital essence, 1 ethanol, 2 water. Makes 3.75.
    {"["}bold]Minor elixir of life[/bold]: 3 vital essence, 1 mercury, 1 hydrogen. Makes 5.
    {"["}bold]Lesser antidote[/bold]: 3 vital essence, 1 poison, 1 carbon. Makes 5.
    {"["}bold]Lesser cheetah's elixir[/bold]: 3 voltaic salts, 1 vital essence, 1 hydrogen. Makes 5.
    {"["}bold]Gecko brew[/bold]: 3 stone suspension, 1 vital essence, 1 sulfur. Makes 5.
    {"["}bold]Emergency escape brew[/bold]: 3 voltaic salts, 1 shadow suspension, 1 phosphorus. Makes 5.
    {"["}bold]Lesser darkvision elixir[/bold]: 3 shadow suspension, 1 ethanol. Makes 2.
    {"["}bold]Giant centipede venom[/bold]: 3 poison, 1 shadow suspension. Makes 3.
    {"["}bold]Lesser alchemist's fire[/bold]: 3 pyro extract, 1 sulfur, 1 phosphorus. Makes 5.
    {"["}bold]Lesser bottled lightning[/bold]: 4 voltaic salts, 1 mercury. Makes 5.

    {"["}head=3]Stronger brews, which need a boiling pot[/head]
    {"["}bold]Lesser healing brew[/bold]: 3 minor healing brew, 0.8 aether catalyst. Makes 3.
    {"["}bold]Moderate healing brew[/bold]: 6 lesser healing brew, 2.6 aether catalyst. Makes 3.
    {"["}bold]Lesser contagion metabolizer[/bold]: 5 lesser antidote, 4.5 aether catalyst. Makes 5.
    {"["}bold]Invisibility brew[/bold]: 3 shadow suspension, 1 mercury, 1.6 aether catalyst. Makes 3.
    {"["}bold]Quickness brew[/bold]: 3 lesser cheetah's elixir, 3 lesser healing brew, 7.5 aether catalyst. Makes 3.
    {"["}bold]Lesser acid resistance brew[/bold]: 3 acid, 1 stone suspension, 4 aether catalyst. Makes 3.
    {"["}bold]Moderate acid resistance brew[/bold]: 6 lesser acid resistance brew, 9 aether catalyst. Makes 3.
    {"["}bold]Lesser cold resistance brew[/bold]: 3 cryo extract, 1 stone suspension, 4 aether catalyst. Makes 3.
    {"["}bold]Moderate cold resistance brew[/bold]: 6 lesser cold resistance brew, 9 aether catalyst. Makes 3.
    {"["}bold]Lesser electricity resistance brew[/bold]: 3 voltaic salts, 1 stone suspension, 4 aether catalyst. Makes 3.
    {"["}bold]Moderate electricity resistance brew[/bold]: 6 lesser electricity resistance brew, 9 aether catalyst. Makes 3.
    {"["}bold]Lesser fire resistance brew[/bold]: 3 pyro extract, 1 stone suspension, 4 aether catalyst. Makes 3.
    {"["}bold]Moderate fire resistance brew[/bold]: 6 lesser fire resistance brew, 9 aether catalyst. Makes 3.
    {"["}bold]Lesser sonic resistance brew[/bold]: 3 hydrogen, 1 stone suspension, 4 aether catalyst. Makes 3.
    {"["}bold]Moderate sonic resistance brew[/bold]: 6 lesser sonic resistance brew, 9 aether catalyst. Makes 3.

    {"["}head=3]Beasts[/head]
    What burns gives pyro extract; frost and deep water, cryo extract; storms and sky, voltaic salts. Oozes give acid, venomous things and fungi poison, the dead shadow suspension, and things of earth and iron stone suspension. Any other beast gives vital essence. The mightier ones also hold aether.

# What a potion says as it takes.
cf-alchemy-popup-swift = Your legs feel light and quick.
cf-alchemy-popup-fortified = Your body steadies itself.
cf-alchemy-popup-grip = Your fingers cling to whatever they touch.
cf-alchemy-popup-flee = Your legs want nothing but to run!
cf-alchemy-vials-regained = Versatile vials regained: {$count}
cf-mode-alchemy-elixir-of-life = Elixir of life
cf-mode-alchemy-metabolizer = Contagion metabolizer (lesser)
cf-metabolizer-wait = The elixir begins working. It will take ten minutes.
cf-metabolizer-immune = Another dose cannot help yet.
cf-mode-alchemy-alchemists-fire = Alchemist's fire
cf-mode-alchemy-bottled-lightning = Bottled lightning
cf-mode-alchemy-antidote = Antidote
cf-mode-alchemy-cheetahs-elixir = Cheetah's elixir
cf-mode-alchemy-darkvision-elixir = Darkvision elixir
cf-mode-vial-acid = Acid vial
cf-mode-vial-cold = Cold vial
cf-mode-vial-electricity = Electricity vial
cf-mode-vial-fire = Fire vial
cf-mode-vial-poison = Poison vial
cf-mode-vial-healing = Healing vial
cf-mode-alchemy-acid-flask = Acid flask
cf-mode-alchemy-frost-vial = Frost vial
cf-mode-alchemy-blight-bomb = Blight bomb
cf-mode-alchemy-dread-ampoule = Dread ampoule
cf-mode-alchemy-glue-bomb = Glue bomb
cf-mode-alchemy-smoke-ball = Smoke ball
