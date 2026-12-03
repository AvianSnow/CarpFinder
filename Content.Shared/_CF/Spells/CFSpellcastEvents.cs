/// <summary>
/// Raised on the action before casting a spell, for effects that may prevent that.
/// Exists here so I don't have to replicate all of the three casting events for every event that could interact with casting spells.>
/// </summary>
public sealed class CFSpellActionUsedEvent(EntityUid spell, EntityUid caster) : CancellableEntityEventArgs
{
    public readonly EntityUid Spell = spell;

    public readonly EntityUid Caster = caster;
}

/// <summary>
/// Raised on the entity when it successfully casts a spell.
/// </summary>
/// <param name="spell"> The action entity that was used.</param>
[ByRefEvent]
public sealed class CFSpellCastEvent(EntityUid spell) : EntityEventArgs
{
    public readonly EntityUid Spell = spell;
}
