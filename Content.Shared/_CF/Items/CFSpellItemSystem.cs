using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Items;

/// <summary>
/// Casting a spell from a wand, a staff or a card (<see cref="CFSpellItemComponent"/>): who may, and what the item pays.
/// <c>CFSpellSystem</c> asks here before it looks for a slot.
/// </summary>
public sealed partial class CFSpellItemSystem : EntitySystem
{
    public const int OverchargeDc = 10;

    private static readonly TimeSpan BurntOutStays = TimeSpan.FromSeconds(65);
    private static readonly TimeSpan EmptyDeckStays = TimeSpan.FromSeconds(3);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFSpellSystem _spells = default!;

    /// <summary>The casting entry a creature would cast this spell with: the first whose tradition has it.</summary>
    public CFCastingEntry? EntryFor(EntityUid caster, ProtoId<CFSpellPrototype> spell)
    {
        if (!TryComp(caster, out CFSpellbookComponent? book) || !_prototypes.TryIndex(spell, out var proto))
            return null;

        foreach (var entry in book.Entries)
        {
            if (proto.Traditions.Contains(entry.Tradition))
                return entry;
        }

        return null;
    }

    /// <summary>The highest rank a creature has spell slots of. 0 for one that casts no ranked spells.</summary>
    public int HighestRank(EntityUid caster)
    {
        var highest = 0;
        if (!TryComp(caster, out CFSpellbookComponent? book))
            return highest;

        foreach (var entry in book.Entries)
        {
            for (var rank = entry.Slots.Count - 1; rank > highest; rank--)
            {
                if (entry.Slots[rank] > 0)
                    highest = rank;
            }
        }

        return highest;
    }

    public bool CanCast(EntityUid caster, Entity<CFSpellComponent> action, CFItemSpellComponent lent)
    {
        return WhyNot(caster, action, lent) == null;
    }

    /// <summary>Why this creature cannot cast this from the item now, as a locale id. Null when it can.</summary>
    public string? WhyNot(EntityUid caster, Entity<CFSpellComponent> action, CFItemSpellComponent lent)
    {
        if (TerminatingOrDeleted(lent.Item) || HasComp<CFSpentSpellItemComponent>(lent.Item))
            return "cf-spell-item-spent";

        if (TryComp(lent.Item, out CFSpellCardsComponent? cards))
            return cards.Cards > 0 ? null : "cf-spell-item-spent";

        if (EntryFor(caster, action.Comp.Spell) == null)
            return "cf-spell-item-not-on-list";

        if (TryComp(lent.Item, out CFWandComponent? wand))
        {
            if (wand.Broken)
                return "cf-wand-is-broken";

            return !wand.Used || wand.Armed && !wand.Overcharged ? null : "cf-wand-is-used";
        }

        if (!TryComp(lent.Item, out CFStaffComponent? staff))
            return null;

        if (staff.Preparer != caster)
            return "cf-staff-not-prepared";

        if (lent.Rank > HighestRank(caster))
            return "cf-staff-rank-too-high";

        return lent.Rank <= staff.Charges || SlotWithCharge(caster, staff, lent.Rank) ? null : "cf-staff-no-charges";
    }

    /// <summary>
    /// A spontaneous caster can put one charge and a slot of the spell's rank into a staff's spell instead of all its charges.
    /// It does so by itself when the charges would not be enough.
    /// </summary>
    private bool SlotWithCharge(EntityUid caster, CFStaffComponent staff, int rank)
    {
        return staff.Charges >= 1
               && CFCastingEntries.TryMain(EntityManager, caster, out var entry)
               && !entry.Prepared
               && rank < entry.Slots.Count
               && entry.Slots[rank] > (rank < entry.Expended.Count ? entry.Expended[rank] : 0);
    }

    /// <summary>Pays for a cast with the item. The spell is then cast at the item's rank. False, with a popup, if it cannot be.</summary>
    public bool TryPay(EntityUid caster, Entity<CFSpellComponent> action, CFItemSpellComponent lent)
    {
        if (WhyNot(caster, action, lent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), caster, caster);
            return false;
        }

        if (!_net.IsServer)
            return true;

        action.Comp.CastRank = lent.Rank;
        if (TryComp(lent.Item, out CFWandComponent? wand))
        {
            PayWand(caster, (lent.Item, wand));
        }
        else if (TryComp(lent.Item, out CFStaffComponent? staff))
        {
            if (lent.Rank <= staff.Charges)
            {
                staff.Charges -= lent.Rank;
            }
            else
            {
                staff.Charges--;
                _spells.TrySpendAnySlot(caster, lent.Rank);
            }

            Dirty(lent.Item, staff);
        }
        else if (TryComp(lent.Item, out CFSpellCardsComponent? cards))
        {
            cards.Cards--;
            Dirty(lent.Item, cards);
            if (cards.Cards <= 0)
                Spend(lent.Item, EmptyDeckStays);
        }

        if (TryComp(lent.Item, out CFSpellItemComponent? item))
            item.CastAt = _timing.CurTime;

        var cast = new CFItemSpellCastEvent(caster, lent.Item);
        RaiseLocalEvent(action, ref cast);
        return true;
    }

    private void PayWand(EntityUid caster, Entity<CFWandComponent> wand)
    {
        if (!wand.Comp.Used)
        {
            wand.Comp.Used = true;
            Dirty(wand);
            return;
        }

        Overcharge(caster, wand, _random.Next(1, 21));
    }

    /// <summary>What the flat check after an overcharged cast does to the wand.</summary>
    public void Overcharge(EntityUid caster, Entity<CFWandComponent> wand, int d20)
    {
        wand.Comp.Armed = false;
        wand.Comp.Overcharged = true;
        wand.Comp.Broken = true;
        Dirty(wand);
        if (d20 >= OverchargeDc)
        {
            _popup.PopupEntity(Loc.GetString("cf-wand-breaks", ("roll", d20)), caster, caster, PopupType.MediumCaution);
            return;
        }

        _popup.PopupEntity(Loc.GetString("cf-wand-burns-out", ("roll", d20)), caster, caster, PopupType.LargeCaution);
        Spend(wand, BurntOutStays);
    }

    private void Spend(EntityUid item, TimeSpan stays)
    {
        EnsureComp<CFSpentSpellItemComponent>(item).GoneAt = _timing.CurTime + stays;
    }

    /// <summary>How many casts of this spell the item has left, and has at most. Null for one that costs it nothing.</summary>
    public (int Left, int Most)? Casts(CFItemSpellComponent lent)
    {
        if (TryComp(lent.Item, out CFSpellCardsComponent? cards))
            return (Math.Max(0, cards.Cards), cards.MaxCards);

        if (TryComp(lent.Item, out CFWandComponent? wand))
            return (wand.Broken || wand.Used && !wand.Armed ? 0 : 1, 1);

        if (lent.Rank > 0 && TryComp(lent.Item, out CFStaffComponent? staff))
            return (staff.Charges / lent.Rank, staff.MaxCharges / lent.Rank);

        return null;
    }
}
