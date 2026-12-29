using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Spells;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Items;

/// <summary>
/// A worn item that keeps one spell, to counteract the same spell with (a Ring of Counterspells). The reaction itself is
/// <see cref="CFReaction.CounterspellStored"/> on the item's <see cref="CFWornMagicComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFStoredSpellComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<CFSpellPrototype>? Spell;

    /// <summary>The rank it was cast at, which is the rank it counteracts at.</summary>
    [DataField, AutoNetworkedField]
    public int Rank;

    /// <summary>The counteract check's modifier, whoever wears it.</summary>
    [DataField]
    public int Modifier = 19;

    /// <summary>The wearer's next spell goes into it.</summary>
    [DataField, AutoNetworkedField]
    public bool Ready;
}

/// <summary>Puts a spell in a <see cref="CFStoredSpellComponent"/> and lets it out.</summary>
public sealed partial class CFStoredSpellSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFIdentifySystem _identify = default!;

    /// <summary>
    /// A spell has just been paid for. True when a ring its caster wears was ready and has taken it in: the spell then does
    /// nothing else. A focus spell is never stored, since none can be counteracted as it is cast.
    /// </summary>
    public bool TryStore(EntityUid caster, Entity<CFSpellComponent> spell)
    {
        if (!_net.IsServer || spell.Comp.Focus || !TryGetReady(caster, out var ring))
            return false;

        ring.Comp.Spell = spell.Comp.Spell;
        ring.Comp.Rank = spell.Comp.Rank > 0
            ? Math.Max(1, spell.Comp.ResolvedRank)
            : CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(caster)?.Level ?? 1);
        ring.Comp.Ready = false;
        Dirty(ring);
        _popup.PopupEntity(Loc.GetString("cf-stored-spell-kept", ("spell", Name(ring.Comp)), ("item", ring.Owner)), caster, caster);
        return true;
    }

    public void Empty(Entity<CFStoredSpellComponent> ring)
    {
        ring.Comp.Spell = null;
        ring.Comp.Rank = 0;
        Dirty(ring);
    }

    public void SetReady(Entity<CFStoredSpellComponent> ring, EntityUid user, bool ready)
    {
        if (ready && ring.Comp.Spell != null)
            return;

        ring.Comp.Ready = ready;
        Dirty(ring);
        _popup.PopupEntity(Loc.GetString(ready ? "cf-stored-spell-ready" : "cf-stored-spell-not-ready", ("item", ring.Owner)), user, user);
    }

    private string Name(CFStoredSpellComponent stored)
    {
        return _prototypes.TryIndex(stored.Spell, out var spell) ? spell.Name : string.Empty;
    }

    private bool TryGetReady(EntityUid wearer, out Entity<CFStoredSpellComponent> ring)
    {
        var slots = _inventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item))
        {
            if (!TryComp(item, out CFStoredSpellComponent? stored) || !stored.Ready || stored.Spell != null
                || CompOrNull<CFWornMagicComponent>(item)?.Wearer != wearer)
            {
                continue;
            }

            ring = (item, stored);
            return true;
        }

        ring = default;
        return false;
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFStoredSpellComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        // Who wears it is the server's to know.
        if (!_net.IsServer || !args.CanInteract || CompOrNull<CFWornMagicComponent>(ent)?.Wearer != args.User)
            return;

        var user = args.User;
        if (ent.Comp.Spell == null)
        {
            var ready = !ent.Comp.Ready;
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(ready ? "cf-stored-spell-verb-ready" : "cf-stored-spell-verb-not-ready"),
                Message = Loc.GetString("cf-stored-spell-verb-ready-desc"),
                Act = () => SetReady(ent, user, ready),
            });
            return;
        }

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-stored-spell-verb-empty"),
            Message = Loc.GetString("cf-stored-spell-verb-empty-desc"),
            Act = () =>
            {
                if (ent.Comp.Spell == null || !_actions.TrySpendActions(user, 1))
                    return;

                _popup.PopupEntity(Loc.GetString("cf-stored-spell-emptied", ("spell", Name(ent.Comp))), user, user);
                Empty(ent);
            },
        });
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFStoredSpellComponent> ent, ref ExaminedEvent args)
    {
        if (!_identify.Knows(args.Examiner, ent))
            return;

        args.PushMarkup(ent.Comp.Spell == null
            ? Loc.GetString(ent.Comp.Ready ? "cf-stored-spell-examine-ready" : "cf-stored-spell-examine-empty")
            : Loc.GetString("cf-stored-spell-examine", ("spell", Name(ent.Comp)), ("rank", ent.Comp.Rank)));
    }
}
