# $modifier is already signed ("+2", "-1"), or empty when it is 0.
cf-weapon-examine-damage = Damage: [color=white]{ $dice }d{ $die }{ $modifier }[/color] [color=yellow]{ $type }[/color]
cf-weapon-examine-proficiency = { $category ->
        [Simple] Simple weapon
        [Martial] Martial weapon
        [Advanced] Advanced weapon
       *[other] Unarmed attack
    }: { $rank ->
        [Untrained] [color=red]you are untrained with it[/color], so your level is not added to attack rolls.
        [Trained] you are [color=white]trained[/color] with it.
        [Expert] you are [color=lightblue]an expert[/color] with it.
        [Master] you are [color=violet]a master[/color] with it.
       *[Legendary] you are [color=gold]legendary[/color] with it.
    }
