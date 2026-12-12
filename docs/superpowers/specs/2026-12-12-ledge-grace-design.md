# Ledge grace: 2 seconds before a creature falls a level

## Why

Players drop through an opening the instant they step over it, so they cannot jump a gap, Leap across or (later)
use a grapple hook. Asked for by the user, 12 December 2026.

## What

- Every creature (anything with `MobState`) that comes over an opening with a level below it hangs at floor height
  for 2 seconds, moving as normal, then falls as now. Getting back onto floor, or a jump carrying it across, ends it.
- Items fall at once, as now. A creature that is unconscious or dead falls at once, and one that becomes so during
  the grace falls then.
- At the end it just falls: no Grab an Edge save (a fall of one level only deals fall damage).
- A creature with the new `Flying` trait (`cfTrait`) never falls through an opening. A creature whose
  CrystallEdge flight is on already never falls (its z-gravity is off).
- The void (open sky with no level below) and chasms keep their own rules.

## Approaches

1. **A marker that turns off z-gravity** (picked). On `CFZTileEnteredEvent` a creature over an opening (ground
   below its level) gets `CFLedgeGraceComponent` with the time it ends; while it lasts, `CFCheckGravityEvent` sets
   gravity to 0, the same hook flight uses. Shared and networked, so the client predicts it and a player does not
   dip and snap back. Small, and uses the hook that exists.
2. A timer inside the vertical physics step. Puts a creature rule into the ported physics core; rejected.
3. Reusing the void's slip. That is server-only and ends in a save and deletion; too different.

## Details left to the builder

- The marker stays, expired, while the creature falls, so crossing more opening tiles mid-fall does not restart
  the grace. It is removed when the creature is over floor again.
- A thrown creature (Leap, jumps) has z-physics off in flight, so it already crosses gaps; the grace only matters
  where the throw ends.
- `Flying` is the trait's id; the roadmap's 2.7 plans it for the void too, which is not done here.
