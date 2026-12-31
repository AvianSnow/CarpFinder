# The chat's Log view: one line for each roll, damage and fall.
cf-chat-view-chat = Chat
cf-chat-view-chat-tooltip = Everything said, by the filters beside the text box.
cf-chat-view-log = Log
cf-chat-view-log-tooltip = Only rolls, damage and healing. To see them among the chat as well, tick Log in the filters beside the text box.

# A weapon, target, source or rolled amount is left empty when there is nothing to say, and begin with a space of their own.
cf-log-attack = { $user } { $result } { $target }{ $weapon }: { $roll }{ $dc }.
cf-log-attack-weapon = {" "}with { $weapon }
cf-log-check = { $user }, { $check }{ $target }: { $roll }{ $dc }. { $result }
cf-log-check-target = {" "}against { $target }
# Left out for a monster's AC or DC.
cf-log-vs-ac = {" "}vs AC { $dc }
cf-log-vs-dc = {" "}vs DC { $dc }
cf-log-group = { $user }, { $check }: { $roll }. Beats { $beaten } of { $count }.
cf-log-damage = { $target } takes { $damage }{ $source }.{ $rolled }
cf-log-source = {" "}from { $source }
cf-log-damage-amount = { $amount } { $type } damage
cf-log-damage-rolled = {" "}({ $rolled } rolled)
cf-log-persistent = persistent { $type }
cf-log-heal = { $target } regains { $amount } Hit Points{ $source }.
cf-log-cast = { $user } casts { $spell }.
cf-log-cast-unknown = { $user } casts a spell.
cf-log-dying = { $target } is dying { $value }.
cf-log-died = { $target } dies.
cf-log-unseen = Someone unseen

cf-log-hit = hits
cf-log-critical-hit = critically hits
cf-log-miss = misses
cf-log-critical-miss = critically misses
cf-log-success = Success
cf-log-critical-success = Critical success
cf-log-failure = Failure
cf-log-critical-failure = Critical failure

cf-log-defense-fortitude = Fortitude save
cf-log-defense-reflex = Reflex save
cf-log-defense-will = Will save
cf-log-defense-perception = Perception
cf-log-defense-armorclass = AC
cf-log-defense-none = check
cf-log-skill-esotericlore = Esoteric Lore

# Under a roll whose result a passing bonus or penalty changed. After Foundry's "PF2e Modifiers Matter".
cf-log-mattered = { $factors } turned { $from } into { $to }!
cf-log-mattered-with = { $factors }, with { $helped }, turned { $from } into { $to }!
cf-log-mattered-together = Together, { $factors } turned { $from } into { $to }!
cf-log-factor-and = {" "}and{" "}
cf-log-factor-by = { $name }'s { $factor }
cf-log-a-hit = a hit
cf-log-a-critical-hit = a critical hit
cf-log-a-miss = a miss
cf-log-a-critical-miss = a critical miss
cf-log-a-success = a success
cf-log-a-critical-success = a critical success
cf-log-a-failure = a failure
cf-log-a-critical-failure = a critical failure

# What those bonuses and penalties are called. Conditions use the HUD's names.
cf-factor-flanking = Flanking
cf-factor-unseen = Unseen attacker
cf-factor-down = Helpless
cf-factor-cover = Cover
cf-factor-shield = Raised shield
cf-factor-protection = Protection
cf-factor-reaction = A reaction
cf-factor-boost = A timely boost
cf-factor-support = Support
cf-factor-sweep = Sweep
cf-factor-taunted = Taunted
cf-factor-guiding-shot = Guiding Shot
cf-factor-water = Fighting in water
cf-factor-grip = Loosened grip
cf-factor-smoke = Smoke
cf-factor-aura = Aura
cf-factor-enemy = An enemy's magic
cf-factor-bon-mot = Bon Mot
cf-factor-battle-cry = Battle Cry
cf-factor-goblin-song = Goblin Song
cf-factor-charge = Charge
cf-factor-curse = Curse
cf-factor-bonus-status = A status bonus
cf-factor-bonus-circumstance = A circumstance bonus
cf-factor-bonus-item = An item bonus
cf-factor-bonus-untyped = A bonus
cf-factor-penalty-status = A status penalty
cf-factor-penalty-circumstance = A circumstance penalty
cf-factor-penalty-item = An item penalty
cf-factor-penalty-untyped = A penalty

cf-log-flat = flat check
cf-log-flat-persistent = flat check to end persistent damage
cf-log-escape = Escape
cf-log-aid = Aid
cf-log-stabilize = Medicine to stabilize
cf-log-recovery = recovery check
cf-log-blast = shot at a lock
cf-log-overdrive = Overdrive
cf-log-unstable = unstable flat check
cf-log-harvest = Survival to harvest
cf-log-shove-item = Shove
cf-log-counteract = counteract check
