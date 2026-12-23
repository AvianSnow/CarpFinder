using System.Diagnostics.CodeAnalysis;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Character;

/// <summary>
/// A creature's ways of casting from spell slots, one <see cref="CFCastingEntry"/> each: the one its class gives, and one
/// for each archetype that brings its own. The first entry is the main one. Read and change entries through
/// <see cref="CFCastingEntries"/> and <c>CFSpellbookSystem</c>.
/// What belongs to one class or one mechanic has a component of its own: <c>CFFocusPoolComponent</c>,
/// <c>CFDivineFontComponent</c>, <c>CFBondedItemComponent</c>, <c>CFApparitionsComponent</c>,
/// <c>CFSustainedSpellsComponent</c> and <c>CFWitchComponent</c>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSpellbookComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<CFCastingEntry> Entries = new();
}

/// <summary>
/// One way of casting from slots: a tradition, the attribute it casts with, whether it prepares, and its slots.
/// A spell action names its entry in <c>CFSpellComponent.Entry</c>, and one that names none uses the main entry.
/// Index 0 of <see cref="Slots"/> is cantrips. Index 1 is rank 1.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class CFCastingEntry
{
    /// <summary>What gave it: <c>class:Cleric</c>, <c>archetype:Witch</c>. See <see cref="CFCastingEntries.ClassEntry"/>.</summary>
    [DataField]
    public string Id = string.Empty;

    [DataField]
    public CFSpellTradition Tradition;

    /// <summary>The attribute its spell attacks and spell DC use.</summary>
    [DataField]
    public CFAbility Ability = CFAbility.Charisma;

    [DataField]
    public List<int> Slots = new();

    /// <summary>
    /// Expended slots per rank, same indexing as <see cref="Slots"/>.
    /// A prepared caster's count here matches its spent <see cref="PreparedSlots"/>, plus any spare slots used.
    /// </summary>
    [DataField]
    public List<int> Expended = new();

    /// <summary>A prepared caster spends a charge of the exact spell. Anyone else spends a slot of the rank.</summary>
    [DataField]
    public bool Prepared;

    /// <summary>What is prepared right now, one entry per charge. Preparing a spell twice is two entries.</summary>
    [DataField]
    public List<CFPreparedSlot> PreparedSlots = new();

    /// <summary>What the next long rest will prepare. The character sheet's Preparation window edits this.</summary>
    [DataField]
    public List<CFPreparedSlot> PlannedSlots = new();

    /// <summary>The spells this caster can prepare. A spell not on this list was granted some other way, and is at will.</summary>
    [DataField]
    public List<ProtoId<CFSpellPrototype>> Repertoire = new();

    /// <summary>The ranks a spontaneous caster learned each spell at, one entry per slot it picked the spell for.</summary>
    [DataField]
    public List<CFPreparedSlot> KnownAtRank = new();

    /// <summary>A spontaneous caster's signature spells, which it can cast at any rank from their own up.</summary>
    [DataField]
    public List<ProtoId<CFSpellPrototype>> SignatureSpells = new();

    /// <summary>Adaptive Adept teaches the first rank only.</summary>
    [DataField]
    public ProtoId<CFSpellPrototype>? AdaptedSpell;

    /// <summary>How many spells each rank can have prepared, same indexing as <see cref="Slots"/>. Excludes spare slots.</summary>
    [DataField]
    public List<int> PreparableSlots = new();

    /// <summary>
    /// Spells a prepared caster can cast in place of any spell it has prepared, at that spell's rank: Summon Animal with
    /// Call of the Wild. The cast spends the prepared spell.
    /// </summary>
    [DataField]
    public List<ProtoId<CFSpellPrototype>> SwapSpells = new();

    /// <summary>Spells that may use a spare slot, one <see cref="Slots"/> has and nothing is prepared in. Divine Font's Heal and Harm.</summary>
    [DataField]
    public List<ProtoId<CFSpellPrototype>> SpareSlotSpells = new();

    /// <summary>The two spells sharing one extra top-rank slot from Divine or Primal Evolution.</summary>
    [DataField]
    public List<ProtoId<CFSpellPrototype>> EvolutionSpells = new();

    [DataField]
    public bool EvolutionSpent;
}

/// <summary>Finding a creature's casting entries. It has no game state, so the HUD and the server read the same answer.</summary>
public static class CFCastingEntries
{
    /// <summary>The id of the entry a class gives.</summary>
    public static string ClassEntry(string classId) => "class:" + classId;

    /// <summary>The id of the entry an archetype gives.</summary>
    public static string ArchetypeEntry(string archetypeId) => "archetype:" + archetypeId;

    public static string DisplayName(IPrototypeManager prototypes, CFCastingEntry entry)
    {
        var tradition = Loc.GetString($"cf-spell-tradition-{entry.Tradition.ToString().ToLowerInvariant()}");
        var id = entry.Id;
        if (id.StartsWith("class:", StringComparison.Ordinal)
            && prototypes.TryIndex(id.Substring(6), out CFClassPrototype? cls))
            return $"{Loc.GetString(cls.Name)} · {tradition}";
        if (id.StartsWith("archetype:", StringComparison.Ordinal)
            && prototypes.TryIndex(id.Substring(10), out CFArchetypePrototype? archetype))
            return $"{Loc.GetString(archetype.Name)} · {tradition}";
        return tradition;
    }

    /// <summary>The main entry: the first one, which is the class's own when the class casts.</summary>
    public static CFCastingEntry? Main(CFSpellbookComponent? book)
    {
        return book is { Entries.Count: > 0 } ? book.Entries[0] : null;
    }

    public static CFCastingEntry? Find(CFSpellbookComponent? book, string id)
    {
        if (book == null || id.Length == 0)
            return null;

        foreach (var entry in book.Entries)
        {
            if (entry.Id == id)
                return entry;
        }

        return null;
    }

    /// <summary>The entry a spell is cast from: the one its action names, or the main one when it names none.</summary>
    public static CFCastingEntry? For(CFSpellbookComponent? book, string entry)
    {
        return Find(book, entry) ?? Main(book);
    }

    public static CFCastingEntry? For(IEntityManager entities, EntityUid caster, string entry = "")
    {
        return entities.TryGetComponent(caster, out CFSpellbookComponent? book) ? For(book, entry) : null;
    }

    public static bool TryFor(IEntityManager entities, EntityUid caster, string entry, [NotNullWhen(true)] out CFCastingEntry? found)
    {
        found = For(entities, caster, entry);
        return found != null;
    }

    public static bool TryMain(IEntityManager entities, EntityUid caster, [NotNullWhen(true)] out CFCastingEntry? found)
    {
        return TryFor(entities, caster, string.Empty, out found);
    }

    /// <summary>The main entry, made if the creature has none. For code that builds a caster, and for tests.</summary>
    public static CFCastingEntry EnsureMain(CFSpellbookComponent book)
    {
        if (book.Entries.Count == 0)
            book.Entries.Add(new CFCastingEntry { Id = "main" });

        return book.Entries[0];
    }

    /// <summary>An entry was changed: sends the spellbook to clients.</summary>
    public static void Dirty(IEntityManager entities, EntityUid caster)
    {
        if (entities.TryGetComponent(caster, out CFSpellbookComponent? book))
            entities.Dirty(caster, book);
    }
}

/// <summary>A spell being sustained.</summary>
[DataDefinition, Serializable, NetSerializable]
public partial struct CFSustainedSpell
{
    [DataField]
    public ProtoId<CFSpellPrototype> Spell;

    [DataField]
    public TimeSpan Started;

    /// <summary>When it was last cast or sustained.</summary>
    [DataField]
    public TimeSpan Last;

    public CFSustainedSpell(ProtoId<CFSpellPrototype> spell, TimeSpan started, TimeSpan last)
    {
        Spell = spell;
        Started = started;
        Last = last;
    }
}

/// <summary>One prepared charge of a spell.</summary>
[DataDefinition, Serializable, NetSerializable]
public partial struct CFPreparedSlot
{
    [DataField]
    public ProtoId<CFSpellPrototype> Spell;

    /// <summary>The slot's rank, an index of <see cref="CFCastingEntry.Slots"/>.</summary>
    [DataField]
    public int Rank;

    [DataField]
    public bool Spent;

    public CFPreparedSlot(ProtoId<CFSpellPrototype> spell, int rank, bool spent = false)
    {
        Spell = spell;
        Rank = rank;
        Spent = spent;
    }
}

/// <summary>Sent by the character sheet. The server checks it, then applies it at the next long rest.</summary>
[Serializable, NetSerializable]
public sealed class CFPlanPreparationEvent : EntityEventArgs
{
    public List<CFPreparedSlot> Slots = new();

    /// <summary>The casting entry being planned. Empty is the main one.</summary>
    public string Entry = string.Empty;
}
