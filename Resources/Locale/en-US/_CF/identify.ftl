# Identify Magic, from the button in a magic item's examine text.
cf-identify-verb = Identify Magic
cf-identify-name-potion = unidentified potion
cf-identify-name-item = unidentified magic item
cf-identify-cursed = [color=red]This item carries a curse.[/color]
cf-identify-no-curse = You find no curse on this item.

cf-identify-alchemy = Identify Alchemy
cf-identify-alchemy-requirements = Test the item for 15 seconds. You need training in Crafting, an alchemist’s toolkit in hand or on your belt, and a free hand.
cf-identify-alchemy-failure = The test was inconclusive. You can try again.
cf-identify-name-alchemy = unidentified alchemical item
cf-identify-unknown-alchemy = You need an alchemist’s toolkit to learn what this does.
cf-identify-alchemy-unknown = Alchemy — [color=gray]not identified[/color]
cf-identify-alchemy-known = Alchemy — identified as [color=violet]{ $name }[/color]
cf-identify-verb-message = Spend { $cost ->
    [one] one action
   *[other] { $cost } actions
} on a secret check with Arcana, Nature, Occultism or Religion against the item's DC.
cf-identify-untrained = You need to be trained in Arcana, Nature, Occultism or Religion to identify magic.
cf-identify-failed-today = You could not make sense of this magic. You can try again after a long rest.
cf-identify-failure = You cannot make sense of its magic. You can try again after a long rest.
cf-identify-success = You identify it: { $name }.

cf-identify-unknown-potion = It's some sort of potion. You're not sure what it does.
cf-identify-unknown-item = It's a magic item of some sort. You're not sure what it does.

cf-identify-examine-unknown = Magic: [color=gray]not identified[/color]
cf-identify-examine-known = Magic: identified as [color=violet]{ $name }[/color]
# $bonus is already signed ("+4"), or empty when it is 0.
cf-identify-examine-heal = Heals [color=white]{ $dice }d{ $die }{ $bonus }[/color] Hit Points.
cf-identify-examine-runes = Runes: [color=violet]{ $runes }[/color]

cf-identify-rune-potency = +{ $value }
cf-identify-rune-striking = { $grade ->
        [1] striking
        [2] greater striking
       *[3] major striking
    }
cf-identify-rune-reinforcing = { $grade ->
        [1] minor reinforcing
        [2] lesser reinforcing
       *[3] moderate reinforcing
    }
cf-identify-rune-resilient = { $grade ->
        [1] resilient
        [2] greater resilient
       *[3] major resilient
    }
