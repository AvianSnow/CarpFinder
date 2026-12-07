namespace Content.Shared.CF.Spells;

/// <summary>
/// Raised on a caster who has just paid for a spell, before it resolves. Anything that follows a cast listens here, so
/// <see cref="CFSpellSystem"/> does not have to know about it.
/// </summary>
/// <param name="Spell">The spell's action entity.</param>
[ByRefEvent]
public readonly record struct CFSpellCastEvent(EntityUid Spell);
