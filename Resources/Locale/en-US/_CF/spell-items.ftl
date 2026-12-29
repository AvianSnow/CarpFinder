# Wands, staves and cantrip decks

cf-spell-item-action = { $spell } ({ $kind }{ $rank ->
    [0] {""}
   *[other] , rank { $rank }
})
cf-spell-item-spent = There is no magic left in it.
cf-spell-item-not-on-list = You cannot cast it: the spell is not on your list.
cf-spell-item-examine-spent = [color=#a04040]Its magic is burnt out.[/color]
cf-spell-cards-examine = { $cards ->
    [one] One card is left.
   *[other] { $cards } cards are left.
}

cf-wand-is-used = You have cast from this wand today. Right-click it to overcharge it.
cf-wand-is-broken = The wand is broken. Someone has to repair it.
cf-wand-armed = The wand hums. Casting from it again breaks it, or burns it out for good.
cf-wand-breaks = Flat check { $roll }: the wand cracks. It can be repaired.
cf-wand-burns-out = Flat check { $roll }: the wand burns out for good!
cf-wand-verb-overcharge = Overcharge
cf-wand-verb-disarm = Let the overcharge go
cf-wand-verb-overcharge-desc = Cast from it once more today. Then a DC 10 flat check: on a success the wand is broken, on a failure it is destroyed.
cf-wand-examine-ready = It is ready to cast.
cf-wand-examine-used = It has been used today. A long rest makes it ready again.
cf-wand-examine-armed = [color=#d08030]It is overcharged and hums.[/color]
cf-wand-examine-broken = [color=#d08030]It is broken.[/color] Repair it with a Crafting check.
cf-wand-mended = The wand is whole again. A long rest makes it ready.
cf-wand-not-mended = You cannot get the wand to hold together.
cf-wand-needs-cast = Cast from the wand first.
cf-wand-needs-ghosts = The wand's ghosts are not with you.
cf-wand-ghosts-not-frightened = It has to be frightened 1.
cf-wand-ghosts-loose = Ghosts howl past!

cf-staff-not-prepared = You have not prepared this staff.
cf-staff-rank-too-high = You cannot cast spells of that rank yet.
cf-staff-no-charges = The staff has too few charges left.
cf-staff-prepared = You prepare the staff. It has { $charges } charges.
cf-staff-charged = You pour a spell slot into the staff. It has { $charges } charges.
cf-staff-verb-prepare = Prepare the staff
cf-staff-verb-prepare-desc = It gets as many charges as your highest spell rank. You can prepare one staff between long rests, and a long rest prepares the one you carry.
cf-staff-verb-give-slot = Give up a rank { $rank } spell
cf-staff-verb-give-slot-desc = Lose a prepared spell for { $rank } more charges. Once a day.
cf-staff-examine-yours = You have prepared it: { $charges } of { $most } charges.
cf-staff-examine-unprepared = A spellcaster has to prepare it before it will cast for them.
