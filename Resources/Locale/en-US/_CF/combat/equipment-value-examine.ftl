# $modifier is already signed ("+2", "-1"), or empty when it is 0.
cf-weapon-examine-damage = Damage: [color=white]{ $dice }d{ $die }{ $modifier }[/color] [color=yellow]{ $type }[/color]
cf-weapon-examine-proficiency = { $category ->
        [Simple] Simple weapon
        [Martial] Martial weapon
        [Advanced] Advanced weapon
       *[other] Unarmed attack
    }: { $rankText }

# The examiner's rank, one word, passed as $rankText to weapons and armor.
cf-examine-rank = { $rank ->
        [Untrained] [color=red]Untrained[/color]
        [Trained] [color=white]Trained[/color]
        [Expert] [color=lightblue]Expert[/color]
        [Master] [color=violet]Master[/color]
       *[Legendary] [color=gold]Legendary[/color]
    }

# $details is the joined cf-armor-examine-* parts below, each starting with ", ".
cf-armor-examine-stats = AC: [color=white]+{ $ac }[/color]{ $details }
cf-armor-examine-dex-cap = , Dex cap [color=white]+{ $cap }[/color]
cf-armor-examine-check-penalty = , check penalty [color=orange]{ $penalty }[/color]
cf-armor-examine-speed-penalty = , Speed [color=orange]{ $penalty } feet[/color]
cf-armor-examine-strength = , Strength [color=white]+{ $strength }[/color]
cf-armor-examine-proficiency = { $category ->
        [Unarmored] Clothing
        [Light] Light armor
        [Medium] Medium armor
       *[Heavy] Heavy armor
    }: { $rankText }

cf-shield-examine-block = Shield Block: { $known ->
        [true] [color=white]Known[/color]
       *[false] [color=red]Not known[/color]
    }
