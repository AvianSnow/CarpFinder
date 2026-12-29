using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Spells;

/// <summary>
/// Changes what a caster's spellbook holds: its casting entries, and what each can prepare. Paying for a cast is
/// <see cref="CFSpellSystem"/>, and finding an entry is <see cref="CFCastingEntries"/>.
/// </summary>
public sealed partial class CFSpellbookSystem : EntitySystem
{
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    /// <summary>
    /// Adds a casting entry, or returns the one the creature already has by that id, unchanged. A class's own entry is
    /// added first, so it is the main one.
    /// </summary>
    public CFCastingEntry AddEntry(EntityUid mob, string id, CFSpellTradition tradition, CFAbility ability, bool prepared)
    {
        var book = EnsureComp<CFSpellbookComponent>(mob);
        if (CFCastingEntries.Find(book, id) is { } existing)
            return existing;

        var entry = new CFCastingEntry
        {
            Id = id,
            Tradition = tradition,
            Ability = ability,
            Prepared = prepared,
        };

        // Index 0 is cantrips, which are at will: an entry needs no count of them.
        entry.Slots.Add(0);
        entry.Expended.Add(0);
        entry.PreparableSlots.Add(0);
        book.Entries.Add(entry);
        Dirty(mob, book);
        return entry;
    }

    /// <summary>
    /// Takes a casting entry away, with every spell action cast from it. False if the creature has no such entry.
    /// Spells given outside any entry stay.
    /// </summary>
    public bool RemoveEntry(EntityUid mob, string id)
    {
        if (!TryComp(mob, out CFSpellbookComponent? book) || CFCastingEntries.Find(book, id) is not { } entry)
            return false;

        book.Entries.Remove(entry);
        Dirty(mob, book);

        var gone = new List<EntityUid>();
        foreach (var action in _actions.GetActions(mob))
        {
            if (TryComp(action, out CFSpellComponent? spell) && spell.Entry == id && !HasComp<Content.Shared.CF.Items.CFItemSpellComponent>(action))
                gone.Add(action);
        }

        foreach (var action in gone)
        {
            _actions.RemoveAction(mob, action);
        }

        return true;
    }

    /// <summary>
    /// Sets an entry's slots per rank, from rank 1. A prepared entry can prepare that many. Slots already spent stay spent.
    /// </summary>
    public void SetSlots(EntityUid mob, string id, List<int> slots)
    {
        if (!TryComp(mob, out CFSpellbookComponent? book) || CFCastingEntries.Find(book, id) is not { } entry)
            return;

        var cantrips = entry.Slots.Count > 0 ? entry.Slots[0] : 0;
        entry.Slots = new List<int> { cantrips };
        entry.Slots.AddRange(slots);
        entry.PreparableSlots = new List<int>(entry.Slots);
        while (entry.Expended.Count < entry.Slots.Count)
        {
            entry.Expended.Add(0);
        }

        Dirty(mob, book);
    }

    /// <summary>
    /// Adds a spell to what a prepared entry can prepare, and gives its action. A cantrip is simply known.
    /// </summary>
    /// <param name="entry">The entry that learns it. Empty is the main one, made if the creature has none.</param>
    /// <param name="startPrepared">
    /// The spell comes prepared once, on top of the entry's slots, so a new character can cast it before its first long
    /// rest. That charge is not planned: after the rest the spell is only there if the caster prepared it in a slot.
    /// </param>
    public void AddToRepertoire(EntityUid mob, ProtoId<CFSpellPrototype> spell, string entry = "", bool startPrepared = false)
    {
        if (!_prototypes.TryIndex(spell, out var proto))
            return;

        var book = EnsureComp<CFSpellbookComponent>(mob);
        var into = CFCastingEntries.Find(book, entry) ?? CFCastingEntries.EnsureMain(book);
        _features.GrantSpell(mob, spell, into.Id);
        if (proto.Rank < 1 || into.Repertoire.Contains(spell))
            return;

        into.Repertoire.Add(spell);
        if (startPrepared && into.Prepared)
            into.PreparedSlots.Add(new CFPreparedSlot(spell, proto.Rank));

        Dirty(mob, book);
    }

    /// <summary>
    /// A casting entry learns a ranked spell. A prepared entry can prepare it from now on, and has it prepared at once in
    /// a slot of that rank nothing is prepared in. A spontaneous entry knows it at that rank.
    /// </summary>
    public void Learn(EntityUid mob, ProtoId<CFSpellPrototype> spell, string entry, int rank)
    {
        if (!TryComp(mob, out CFSpellbookComponent? book) || CFCastingEntries.Find(book, entry) is not { } into)
            return;

        _features.GrantSpell(mob, spell, into.Id);
        if (!into.Prepared)
        {
            if (!into.KnownAtRank.Exists(known => known.Spell == spell && known.Rank == rank))
                into.KnownAtRank.Add(new CFPreparedSlot(spell, rank));

            Dirty(mob, book);
            return;
        }

        if (!into.Repertoire.Contains(spell))
            into.Repertoire.Add(spell);

        var prepared = into.PreparedSlots.FindAll(slot => slot.Rank == rank).Count;
        var slots = rank < into.PreparableSlots.Count ? into.PreparableSlots[rank] : 0;
        if (prepared < slots)
        {
            into.PreparedSlots.Add(new CFPreparedSlot(spell, rank));
            into.PlannedSlots.Add(new CFPreparedSlot(spell, rank));
        }

        Dirty(mob, book);
    }

    /// <summary>
    /// Divine Font: extra slots of the highest rank, one per point of Charisma and at least one, for the spells the
    /// character's deity offers, or Heal and Harm with no deity.
    /// </summary>
    public void GiveDivineFont(EntityUid mob)
    {
        if (!TryComp(mob, out CFSpellbookComponent? comp)
            || CFCastingEntries.Main(comp) is not { } book
            || book.Slots.Count <= 1
            || HasComp<CFDivineFontComponent>(mob))
        {
            return;
        }

        var font = EnsureComp<CFDivineFontComponent>(mob);
        var charisma = CompOrNull<CFAbilityScoreComponent>(mob)?.GetModifier(CFAbility.Charisma) ?? 0;
        font.FontSlots = Math.Max(1, charisma);
        Dirty(mob, font);
        AddFontSlots(mob, book);

        var build = CompOrNull<CFExperienceComponent>(mob)?.Build;
        if (build != null && CFClassChoices.SelectedDeity(_prototypes, build) is { DivineFont.Count: > 0 } deity)
        {
            book.SpareSlotSpells.AddRange(deity.DivineFont);
        }
        else
        {
            book.SpareSlotSpells.Add("Heal");
            book.SpareSlotSpells.Add("Harm");
        }

        while (book.Expended.Count < book.Slots.Count)
        {
            book.Expended.Add(0);
        }

        Dirty(mob, comp);
    }

    /// <summary>
    /// Puts Divine Font's slots on the highest rank the entry has slots of. Called when the font is given, and again each
    /// time the slots are set from the class's table, so the font moves up with the Cleric.
    /// </summary>
    public void AddFontSlots(EntityUid mob, CFCastingEntry book)
    {
        if (!TryComp(mob, out CFDivineFontComponent? font) || font.FontSlots <= 0)
            return;

        for (var rank = book.Slots.Count - 1; rank > 0; rank--)
        {
            if (book.Slots[rank] <= 0)
                continue;

            book.Slots[rank] += font.FontSlots;
            return;
        }
    }
}
