using Content.Shared.Examine;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Modular;

/// <summary>
/// Which cosmetic piece sits in each slot of an armor or weapon. Pieces change no number.
/// After CP14's modular crafting (<c>CP14SharedModularCraftSystem</c>), which built items from parts.
/// </summary>
public sealed partial class CFModularSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFModularComponent> ent, ref MapInitEvent args)
    {
        foreach (var part in ent.Comp.Preset)
        {
            if (_prototypes.TryIndex(part, out var proto))
                TrySet(ent, proto.Slot, part);
        }
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFModularComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Installed.Count == 0)
            return;

        var names = new List<string>();
        foreach (var slot in ent.Comp.Slots)
        {
            if (ent.Comp.Installed.TryGetValue(slot, out var part) && _prototypes.TryIndex(part, out var proto))
                names.Add(Loc.GetString(proto.Name));
        }

        args.PushMarkup(Loc.GetString("cf-modular-examine", ("pieces", string.Join(", ", names))));
    }

    /// <summary>Whether <paramref name="part"/> can go in <paramref name="slot"/> of this item.</summary>
    public bool Fits(Entity<CFModularComponent> item, ProtoId<CFModularSlotPrototype> slot, ProtoId<CFModularPartPrototype> part)
    {
        return item.Comp.Slots.Contains(slot)
               && _prototypes.TryIndex(part, out var proto)
               && proto.Slot == slot
               && proto.Group == item.Comp.Group;
    }

    /// <summary>Puts <paramref name="part"/> in <paramref name="slot"/>, or empties the slot when it is null.</summary>
    public bool TrySet(Entity<CFModularComponent> item, ProtoId<CFModularSlotPrototype> slot, ProtoId<CFModularPartPrototype>? part)
    {
        if (!item.Comp.Slots.Contains(slot))
            return false;

        if (part is { } chosen)
        {
            if (!Fits(item, slot, chosen))
                return false;

            item.Comp.Installed[slot] = chosen;
        }
        else if (!item.Comp.Installed.Remove(slot))
        {
            return true;
        }

        Dirty(item);
        var ev = new CFModularChangedEvent();
        RaiseLocalEvent(item, ref ev);
        return true;
    }

    /// <summary>Every piece made for this group and slot, by name.</summary>
    public List<CFModularPartPrototype> PartsFor(string group, ProtoId<CFModularSlotPrototype> slot)
    {
        var parts = new List<CFModularPartPrototype>();
        foreach (var part in _prototypes.EnumeratePrototypes<CFModularPartPrototype>())
        {
            if (part.Group == group && part.Slot == slot)
                parts.Add(part);
        }

        parts.Sort((a, b) => string.CompareOrdinal(Loc.GetString(a.Name), Loc.GetString(b.Name)));
        return parts;
    }
}
