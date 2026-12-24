## The Game Master panel.

cf-gm-edited = A Game Master has changed your character: you are now a { $class }. { $levels ->
    [0] You are at level 1.
    [one] You are back at level 1 with all your XP: take your level again on the Level Up tab.
   *[other] You are back at level 1 with all your XP: take your { $levels } levels again on the Level Up tab.
}
cf-gm-left-at-feet = { $count ->
    [one] One item the new body could not wear is at its feet.
   *[other] { $count } items the new body could not wear are at its feet.
}
cf-gm-missing-class-choice = Pick an option for every class choice.
cf-gm-missing-heritage = Pick a heritage for the new ancestry.

cmd-gmpanel-desc = Opens the Game Master panel.
cmd-gmpanel-help = Usage: gmpanel

cf-gm-gave-xp = Gave { $amount } XP to { $count ->
    [1] { $name }
   *[other] { $count } characters
}.
cf-gm-gave-coins = Gave { $copper } copper to { $name }.
cf-gm-gave-nothing = Nothing was given to { $name }.
cf-gm-granted-spell = { $name } can now cast { $spell }.
cf-gm-spell-refused = { $name } cannot be given { $spell }.
cf-gm-edit-applied = { $name } is rebuilt and back at level 1 with all their XP.
cf-gm-edit-notacharacter = { $name } is not a player character.
cf-gm-edit-cannotreset = { $name } must be on their feet to be edited.
cf-gm-edit-incomplete = The edit for { $name } is missing picks.
cf-gm-edit-bodyswapfailed = A new body could not be made for { $name }. Nothing was changed.

cf-gm-button-tooltip = Game Master panel
cf-gm-title = Game Master
cf-gm-search = Search players
cf-gm-no-players = No player characters in the round.
cf-gm-refresh = Refresh
cf-gm-approvals = Approvals ({ $count })
cf-gm-no-approvals = No requests are waiting.
cf-gm-request-badge = Request
cf-gm-request-line = Level { $level }: { $from } → { $to }
cf-gm-view-sheet = View sheet
cf-gm-decline = Decline
cf-gm-approve = Approve
cf-gm-row-summary = { $ancestry } { $class } · L{ $level }
cf-gm-pick-someone = Pick a character on the left.
cf-gm-heritage = { " " }({ $heritage })
cf-gm-summary = { $ancestry }{ $heritage } · { $background } · { $class } · Level { $level }
cf-gm-detail = { $player } · { $party } · HP { $hp }/{ $maxHp } · { $xp } XP · { $coins }
cf-gm-no-player = No player
cf-gm-no-party = No party
cf-gm-quick-xp = + XP
cf-gm-quick-gold = + Gold
cf-gm-not-in-view = This character is not in view yet.
cf-gm-tab-sheet = Sheet
cf-gm-tab-edit = Edit build
cf-gm-tab-spells = Spells
cf-gm-tab-give = Give
cf-gm-tab-approvals = Approvals
cf-gm-edit-soon = Pick a character to edit their build.
cf-gm-spells-soon = Pick a character to grant spells.
cf-gm-give-xp = Experience
cf-gm-xp-minor = Minor
cf-gm-xp-moderate = Moderate
cf-gm-xp-major = Major
cf-gm-whole-party = Give it to their whole party
cf-gm-give-xp-button = Give XP
cf-gm-give-coins = Coins
cf-gm-pp = pp
cf-gm-gp = gp
cf-gm-sp = sp
cf-gm-cp = cp
cf-gm-give-coins-button = Give coins

cf-gm-apply = Apply
cf-gm-edit-ancestry = Ancestry
cf-gm-edit-heritage = Heritage
cf-gm-edit-background = Background
cf-gm-edit-class = Class
cf-gm-edit-deity = Deity
cf-gm-edit-class-feat = Class feat
cf-gm-edit-none = None
cf-gm-edit-missing = Still to pick: { $missing }
cf-gm-edit-warning = A new ancestry gives a new body with that ancestry's default look. Spells granted from the panel are lost.
cf-gm-edit-preview = { $name } goes back to level 1 as a { $class } and keeps { $xp } XP{ $retake ->
    [0] .
   *[other] , taking levels 2 to { $top } again on the Level Up tab.
} Gear and coins stay.
cf-gm-spell-search = Search spells
cf-gm-spells-known = Known and prepared
cf-gm-spells-grant = Grant a spell
cf-gm-spells-warning = A caster learns it into their main casting entry; anyone else casts it at will. Editing the build takes it away.
cf-gm-spells-none = None
cf-gm-spells-entry = { $entry }: { $spells }
cf-gm-spell-row = { $name } (rank { $rank })
cf-gm-grant = Grant
cf-gm-apply-confirm = Confirm: back to level 1{ $levels ->
    [0] {""}
   *[other] , { $levels } levels to take again
}
cf-gm-edit-changed-meanwhile = The character changed since you started: only your picks above will be applied.
cf-gm-spells-cantrips = Cantrips ({ $count })
cf-gm-spells-rank = Rank { $rank } ({ $count })
cf-gm-spells-cantrips-short = Cantrips
cf-gm-spells-rank-short = Rank { $rank }
cf-gm-read-only = Read-only view. Rolls are not made from here.
cf-gm-build-title = Build
cf-gm-build-ancestry = Ancestry and heritage ({ $count })
cf-gm-build-background = Background ({ $count })
cf-gm-build-class = Class and options ({ $count })
cf-gm-build-features = Class features ({ $count })
cf-gm-build-feats = Feats ({ $count })
cf-gm-build-spells = Spells ({ $count })
cf-gm-build-languages = Languages ({ $count })
cf-gm-build-option = { $slot }: { $name }
cf-gm-build-deity = Deity: { $name }
cf-gm-build-at-level = L{ $level } { $name }
cf-gm-build-no-text = No description.
cf-gm-edit-section-origin = Origin
cf-gm-edit-section-background = Background
cf-gm-edit-section-class = Class
cf-gm-edit-section-ability-boosts = Ability boosts
cf-gm-edit-section-spells = Spells
cf-gm-edit-ancestry-boost = Ancestry boost { $slot }
cf-gm-edit-ancestry-feat = Ancestry feat
cf-gm-edit-background-boost = Background boost
cf-gm-edit-background-free-boost = Background free boost
cf-gm-edit-background-skill = Background skill { $slot }
cf-gm-edit-class-skill = Class skill { $slot }
cf-gm-edit-free-boost = Free boost { $slot }
cf-gm-edit-cantrip = Cantrip { $slot }
cf-gm-edit-spell = Rank { $rank } spell { $slot }
cf-gm-edit-no-spells = This class casts no spells at level 1.
