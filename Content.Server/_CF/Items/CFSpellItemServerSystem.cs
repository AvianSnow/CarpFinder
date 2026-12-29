using Content.Server.CF.Rest;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Items;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Spells;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Items;

/// <summary>
/// The server's side of wands, staves and cantrip decks: lending their spells to whoever holds them, what a long rest
/// gives back, preparing a staff, overcharging and mending a wand.
/// </summary>
public sealed partial class CFSpellItemServerSystem : EntitySystem
{
    private const float MendSeconds = 12f;

    /// <summary>How deep a bag in a bag is searched for wands.</summary>
    private const int BagDepth = 4;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFIdentifySystem _identify = default!;
    [Dependency] private CFSpellItemSystem _items = default!;
    [Dependency] private CFSpellSystem _spells = default!;

    #region Lending

    [SubscribeLocalEvent]
    private void OnGetActions(Entity<CFSpellItemComponent> ent, ref GetItemActionsEvent args)
    {
        if (!args.InHands || HasComp<CFSpentSpellItemComponent>(ent))
            return;

        var spells = ent.Comp.Spells;
        while (ent.Comp.ActionEntities.Count < spells.Count + ent.Comp.Actions.Count)
        {
            ent.Comp.ActionEntities.Add(null);
        }

        for (var i = 0; i < ent.Comp.ActionEntities.Count; i++)
        {
            var known = ent.Comp.ActionEntities[i];
            var action = known;
            args.AddAction(ref action, i < spells.Count ? spells[i].Action : ent.Comp.Actions[i - spells.Count]);
            ent.Comp.ActionEntities[i] = action;
            if (action is not { } uid || i >= spells.Count || !TryComp(uid, out CFSpellComponent? spell))
                continue;

            if (known == null)
            {
                var lent = EnsureComp<CFItemSpellComponent>(uid);
                lent.Item = ent;
                lent.Rank = spells[i].Rank;
                Dirty(uid, lent);
                Label(ent, uid, spells, i);
            }

            // The holder's own numbers: their attribute, and their tradition.
            spell.Entry = _items.EntryFor(args.User, spell.Spell)?.Id ?? string.Empty;
            Dirty(uid, spell);
        }
    }

    /// <summary>Tells the item's spell from the caster's own on the HUD, and two ranks of one spell from each other.</summary>
    private void Label(EntityUid item, EntityUid action, List<CFSpellItemSpell> spells, int index)
    {
        var kind = HasComp<CFWandComponent>(item) ? "wand" : HasComp<CFStaffComponent>(item) ? "staff" : "card";
        _meta.SetEntityName(action, Loc.GetString("cf-spell-item-action",
            ("spell", Name(action)),
            ("kind", kind),
            ("rank", spells[index].Rank)));
    }

    #endregion

    #region Rest

    /// <summary>
    /// A night's sleep: every wand carried is ready again, and a spellcaster prepares the staff they carry. A wand another
    /// sleeper has just made ready waits as long as a long rest does.
    /// </summary>
    public void Rest(EntityUid mob)
    {
        var bond = CompOrNull<CFStaffBondComponent>(mob);
        var carried = new List<EntityUid>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(mob))
        {
            Collect(item, carried, 0);
        }

        Entity<CFStaffComponent>? staff = null;
        var rested = new CFItemRestedEvent(mob);
        foreach (var item in carried)
        {
            RaiseLocalEvent(item, ref rested);
            if (TryComp(item, out CFWandComponent? wand) && !Fresh(wand.RestedAt))
            {
                wand.RestedAt = _timing.CurTime;
                wand.Used = false;
                wand.Armed = false;
                wand.Overcharged = false;
                Dirty(item, wand);
            }

            // Their own staff before any other, and then the first one found, which is what is in hand or worn.
            if (TryComp(item, out CFStaffComponent? found) && (staff == null || bond?.Staff == item) && MayPrepare(mob, (item, found)))
                staff = (item, found);
        }

        RemComp<CFStaffBondComponent>(mob);
        if (staff is { } chosen)
            Prepare(mob, chosen);
    }

    private void Collect(EntityUid item, List<EntityUid> found, int depth)
    {
        found.Add(item);
        if (depth >= BagDepth || !TryComp(item, out ContainerManagerComponent? manager))
            return;

        foreach (var container in _containers.GetAllContainers(item, manager))
        {
            foreach (var inside in container.ContainedEntities)
            {
                Collect(inside, found, depth + 1);
            }
        }
    }

    private bool Fresh(TimeSpan? at)
    {
        return at is { } time && _timing.CurTime - time < CFLongRestSystem.Cooldown;
    }

    /// <summary>
    /// A spellcaster with slots and at least one of the staff's spells on their list. A staff someone else has prepared
    /// lately is theirs until it could be prepared anew.
    /// </summary>
    public bool MayPrepare(EntityUid mob, Entity<CFStaffComponent> staff)
    {
        if (staff.Comp.Preparer != mob && Fresh(staff.Comp.PreparedAt)
            || _items.HighestRank(mob) <= 0
            || !TryComp(staff, out CFSpellItemComponent? item))
        {
            return false;
        }

        foreach (var spell in item.Spells)
        {
            if (_prototypes.TryIndex(spell.Action, out var action)
                && action.TryComp<CFSpellComponent>(out var data, Factory)
                && _items.EntryFor(mob, data.Spell) != null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Charges the staff with the rank of the caster's highest slot. One staff to a caster a day.</summary>
    public void Prepare(EntityUid mob, Entity<CFStaffComponent> staff)
    {
        EnsureComp<CFStaffBondComponent>(mob).Staff = staff;
        staff.Comp.Preparer = mob;
        staff.Comp.PreparedAt = _timing.CurTime;
        staff.Comp.MaxCharges = _items.HighestRank(mob);
        staff.Comp.Charges = staff.Comp.MaxCharges;
        Dirty(staff);
        _popup.PopupEntity(Loc.GetString("cf-staff-prepared", ("charges", staff.Comp.Charges)), mob, mob);
    }

    /// <summary>A prepared caster gives up one prepared slot for as many more charges as its rank, once a day.</summary>
    public bool TryGiveSlot(EntityUid mob, Entity<CFStaffComponent> staff, int rank)
    {
        if (staff.Comp.Preparer != mob
            || !TryComp(mob, out CFStaffBondComponent? bond)
            || bond.Staff != staff.Owner
            || bond.GaveSlot
            || rank < 1
            || !CFCastingEntries.TryMain(EntityManager, mob, out var entry)
            || !entry.Prepared
            || !_spells.TrySpendAnySlot(mob, rank))
        {
            return false;
        }

        bond.GaveSlot = true;
        staff.Comp.Charges += rank;
        staff.Comp.MaxCharges += rank;
        Dirty(staff);
        _popup.PopupEntity(Loc.GetString("cf-staff-charged", ("charges", staff.Comp.Charges)), mob, mob);
        return true;
    }

    #endregion

    #region Verbs

    [SubscribeLocalEvent]
    private void OnStaffVerbs(Entity<CFStaffComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (!TryComp(user, out CFStaffBondComponent? bond))
        {
            if (!MayPrepare(user, ent))
                return;

            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-staff-verb-prepare"),
                Message = Loc.GetString("cf-staff-verb-prepare-desc"),
                Act = () =>
                {
                    if (!HasComp<CFStaffBondComponent>(user) && MayPrepare(user, ent))
                        Prepare(user, ent);
                },
            });
            return;
        }

        if (ent.Comp.Preparer != user
            || bond.GaveSlot
            || !CFCastingEntries.TryMain(EntityManager, user, out var entry)
            || !entry.Prepared)
        {
            return;
        }

        for (var i = 1; i < entry.Slots.Count; i++)
        {
            var rank = i;
            if (!entry.PreparedSlots.Exists(slot => slot.Rank == rank && !slot.Spent))
                continue;

            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-staff-verb-give-slot", ("rank", rank)),
                Message = Loc.GetString("cf-staff-verb-give-slot-desc", ("rank", rank)),
                Act = () => TryGiveSlot(user, ent, rank),
            });
        }
    }

    [SubscribeLocalEvent]
    private void OnWandVerbs(Entity<CFWandComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || HasComp<CFSpentSpellItemComponent>(ent))
            return;

        var user = args.User;
        if (ent.Comp.Broken)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-skill-repair"),
                Act = () => StartMending(user, ent),
            });
            return;
        }

        if (!ent.Comp.Used || ent.Comp.Overcharged)
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(ent.Comp.Armed ? "cf-wand-verb-disarm" : "cf-wand-verb-overcharge"),
            Message = Loc.GetString("cf-wand-verb-overcharge-desc"),
            Act = () => SetArmed(user, ent, !ent.Comp.Armed),
        });
    }

    /// <summary>Choosing to overcharge is a step of its own, so that nobody burns out a wand by pressing its button twice.</summary>
    public void SetArmed(EntityUid user, Entity<CFWandComponent> wand, bool armed)
    {
        if (armed && (!wand.Comp.Used || wand.Comp.Overcharged || wand.Comp.Broken))
            return;

        wand.Comp.Armed = armed;
        Dirty(wand);
        if (armed)
            _popup.PopupEntity(Loc.GetString("cf-wand-armed"), user, user, PopupType.MediumCaution);
    }

    private void StartMending(EntityUid user, EntityUid wand)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, MendSeconds, new CFMendWandDoAfterEvent(), wand, wand)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnMended(Entity<CFWandComponent> ent, ref CFMendWandDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !ent.Comp.Broken || HasComp<CFSpentSpellItemComponent>(ent))
            return;

        args.Handled = true;
        var item = CompOrNull<CFItemComponent>(ent);
        var dc = item != null ? CFCraftingRules.Dc(item.Level, item.Rarity) : CFCraftingRules.LevelDc(0);
        var degree = _conditions.RollSkillAgainst(args.User, "Crafting", CFAbility.Intelligence, dc, out _);
        Mend(ent, degree);
        _popup.PopupEntity(Loc.GetString(degree.IsSuccess() ? "cf-wand-mended" : "cf-wand-not-mended"), args.User, args.User);
    }

    /// <summary>A mended wand is whole, but has still been overcharged today: it casts again after a long rest.</summary>
    public void Mend(Entity<CFWandComponent> wand, CFDegree degree)
    {
        if (!degree.IsSuccess())
            return;

        wand.Comp.Broken = false;
        Dirty(wand);
    }

    #endregion

    #region Examine

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFSpellItemComponent> ent, ref ExaminedEvent args)
    {
        if (!_identify.Knows(args.Examiner, ent))
            return;

        if (HasComp<CFSpentSpellItemComponent>(ent))
        {
            args.PushMarkup(Loc.GetString("cf-spell-item-examine-spent"));
            return;
        }

        if (TryComp(ent, out CFWandComponent? wand))
        {
            args.PushMarkup(Loc.GetString(wand.Broken ? "cf-wand-examine-broken"
                : wand.Armed ? "cf-wand-examine-armed"
                : wand.Used ? "cf-wand-examine-used"
                : "cf-wand-examine-ready"));
        }
        else if (TryComp(ent, out CFStaffComponent? staff))
        {
            args.PushMarkup(staff.Preparer == args.Examiner
                ? Loc.GetString("cf-staff-examine-yours", ("charges", staff.Charges), ("most", staff.MaxCharges))
                : Loc.GetString("cf-staff-examine-unprepared"));
        }
        else if (TryComp(ent, out CFSpellCardsComponent? cards))
        {
            args.PushMarkup(Loc.GetString("cf-spell-cards-examine", ("cards", cards.Cards)));
        }
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var spent = EntityQueryEnumerator<CFSpentSpellItemComponent>();
        while (spent.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.GoneAt)
                QueueDel(uid);
        }
    }
}
