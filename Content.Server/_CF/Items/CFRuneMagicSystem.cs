using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Items;

/// <summary>What an item did for its bearer before any rune, so a rune can be changed without losing it.</summary>
[RegisterComponent]
public sealed partial class CFRuneMagicComponent : Component
{
    [DataField]
    public CFRuneMagic Own = new();
}

/// <summary>Puts what an item's runes do for their bearer into its <see cref="CFWornMagicComponent"/>, beside what is its own.</summary>
public sealed partial class CFRuneMagicSystem : EntitySystem
{
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFWornMagicSystem _worn = default!;

    [SubscribeLocalEvent]
    private void OnWeaponInit(Entity<CFWeaponRunesComponent> ent, ref MapInitEvent args) => Refresh(ent);

    [SubscribeLocalEvent]
    private void OnArmorInit(Entity<CFArmorRunesComponent> ent, ref MapInitEvent args) => Refresh(ent);

    [SubscribeLocalEvent]
    private void OnAccessoryInit(Entity<CFAccessoryRuneComponent> ent, ref MapInitEvent args)
    {
        // One put on in play has no rune in it yet. The change that follows brings it.
        if (!string.IsNullOrEmpty(ent.Comp.Rune.Id))
            Refresh(ent);
    }

    [SubscribeLocalEvent]
    private void OnWeaponChanged(Entity<CFWeaponRunesComponent> ent, ref CFRunesChangedEvent args) => Refresh(ent);

    [SubscribeLocalEvent]
    private void OnArmorChanged(Entity<CFArmorRunesComponent> ent, ref CFRunesChangedEvent args) => Refresh(ent);

    [SubscribeLocalEvent]
    private void OnAccessoryChanged(Entity<CFAccessoryRuneComponent> ent, ref CFRunesChangedEvent args) => Refresh(ent);

    public void Refresh(EntityUid item)
    {
        var carried = false;
        var given = new List<CFRuneMagic>();
        foreach (var rune in _weapons.PropertyRunes(item))
        {
            if (rune.Bearer is not { } magic)
                continue;

            given.Add(magic);
            carried |= rune.On == CFRuneHost.ClanDagger;
        }

        if (!TryComp(item, out CFRuneMagicComponent? before))
        {
            if (given.Count == 0)
                return;

            before = AddComp<CFRuneMagicComponent>(item);
            if (TryComp(item, out CFWornMagicComponent? own))
            {
                before.Own = new CFRuneMagic
                {
                    Bonuses = new List<CFWornBonus>(own.Bonuses),
                    Resistances = new List<CFActiveResistance>(own.Resistances),
                    Actions = new List<EntProtoId>(own.Actions),
                    Reactions = new List<CFReaction>(own.Reactions),
                    WearerHas = new ComponentRegistry(own.WearerHas),
                    WaterWalking = own.WaterWalking,
                };
            }
            else
            {
                // A weapon's rune works in the hand, and armor's and clothes' when worn.
                EnsureComp<CFWornMagicComponent>(item).Held = HasComp<CFWeaponComponent>(item);
            }
        }

        var worn = Comp<CFWornMagicComponent>(item);
        _worn.Change((item, worn), magic => Write(magic, before.Own, given, carried));
    }

    private void Write(CFWornMagicComponent magic, CFRuneMagic own, List<CFRuneMagic> given, bool carried)
    {
        magic.Carried = carried;
        magic.Bonuses = new List<CFWornBonus>(own.Bonuses);
        magic.Resistances = new List<CFActiveResistance>(own.Resistances);
        magic.Reactions = new List<CFReaction>(own.Reactions);
        magic.WearerHas = new ComponentRegistry(own.WearerHas);
        magic.WaterWalking = own.WaterWalking;
        var actions = new List<EntProtoId>(own.Actions);
        foreach (var rune in given)
        {
            magic.Bonuses.AddRange(rune.Bonuses);
            magic.Resistances.AddRange(rune.Resistances);
            magic.Reactions.AddRange(rune.Reactions);
            magic.WaterWalking |= rune.WaterWalking;
            actions.AddRange(rune.Actions);
            foreach (var (name, entry) in rune.WearerHas)
            {
                magic.WearerHas[name] = entry;
            }
        }

        // The reactions are lent anew. An action keeps its entity, and with it the uses it has left today.
        magic.Lent.Clear();
        var kept = new List<EntityUid?>();
        foreach (var action in actions)
        {
            var at = magic.Actions.IndexOf(action);
            if (at < 0 || at >= magic.ActionEntities.Count)
            {
                kept.Add(null);
                continue;
            }

            kept.Add(magic.ActionEntities[at]);
            magic.ActionEntities[at] = null;
        }

        foreach (var left in magic.ActionEntities)
        {
            QueueDel(left);
        }

        magic.Actions = actions;
        magic.ActionEntities = kept;
    }
}
