using Content.Server.Storage.EntitySystems;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Languages;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Items;

/// <summary>
/// Magic items with a rule of their own that is too small for a system: a choker that speaks, a belt that keeps things, a
/// collar that injects, a stone that puts off death, a chest that is a key, and a bead that comes back.
/// </summary>
public sealed partial class CFSmallMagicSystem : EntitySystem
{
    private static readonly SoundPathSpecifier Vanish = new("/Audio/Effects/pop.ogg");
    private static readonly SoundPathSpecifier InjectSound = new("/Audio/Items/hypospray.ogg");

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFAlchemicalItemSystem _alchemy = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFEncumbranceSystem _bulk = default!;
    [Dependency] private CFMagicToySystem _toys = default!;
    [Dependency] private EntityStorageSystem _storage = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var beads = EntityQueryEnumerator<CFReformsComponent>();
        while (beads.MoveNext(out var uid, out var bead))
        {
            if (bead.Thrower is { } thrower)
                Reform((uid, bead), thrower, now);
        }
    }

    #region Choker of Elocution

    [SubscribeLocalEvent]
    private void OnChokerMade(Entity<CFWornLanguagesComponent> ent, ref MapInitEvent args)
    {
        var common = Common();
        _random.Shuffle(common);
        foreach (var language in common)
        {
            if (ent.Comp.Languages.Count >= ent.Comp.Count)
                return;

            if (language != CFLanguageRules.DefaultLanguage && !ent.Comp.Languages.Contains(language))
                ent.Comp.Languages.Add(language);
        }
    }

    private List<ProtoId<CFLanguagePrototype>> Common()
    {
        var found = new List<ProtoId<CFLanguagePrototype>>();
        foreach (var language in _prototypes.EnumeratePrototypes<CFLanguagePrototype>())
        {
            if (language.Rarity == CFRarity.Common)
                found.Add(language.ID);
        }

        found.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return found;
    }

    [SubscribeLocalEvent]
    private void OnChokerWorn(Entity<CFWornLanguagesComponent> ent, ref CFWornMagicBeganEvent args)
    {
        ent.Comp.Given.Clear();
        // A body with no languages speaks plainly and understands everything already.
        if (!TryComp(args.Wearer, out CFLanguagesComponent? languages))
            return;

        foreach (var language in ent.Comp.Languages)
        {
            if (languages.Known.Contains(language))
                continue;

            languages.Known.Add(language);
            ent.Comp.Given.Add(language);
        }

        Dirty(args.Wearer, languages);
    }

    [SubscribeLocalEvent]
    private void OnChokerOff(Entity<CFWornLanguagesComponent> ent, ref CFWornMagicEndedEvent args)
    {
        if (!TryComp(args.Wearer, out CFLanguagesComponent? languages))
            return;

        foreach (var language in ent.Comp.Given)
        {
            languages.Known.Remove(language);
            if (languages.Speaking == language)
                languages.Speaking = null;
        }

        ent.Comp.Given.Clear();
        Dirty(args.Wearer, languages);
    }

    [SubscribeLocalEvent]
    private void OnChokerVerbs(Entity<CFWornLanguagesComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        foreach (var language in Common())
        {
            if (ent.Comp.Languages.Contains(language))
                continue;

            args.Verbs.Add(new Verb
            {
                Category = new VerbCategory("cf-choker-verb", null),
                Text = Loc.GetString(_prototypes.Index(language).Name),
                Act = () => Engrave(ent, language),
            });
        }
    }

    /// <summary>Puts a language on the choker in place of the one that has been there longest.</summary>
    public void Engrave(Entity<CFWornLanguagesComponent> ent, ProtoId<CFLanguagePrototype> language)
    {
        var wearer = CompOrNull<CFWornMagicComponent>(ent)?.Wearer;
        if (wearer is { } before)
        {
            var off = new CFWornMagicEndedEvent(before);
            OnChokerOff(ent, ref off);
        }

        if (ent.Comp.Languages.Count >= ent.Comp.Count)
            ent.Comp.Languages.RemoveAt(0);

        ent.Comp.Languages.Add(language);
        if (wearer is { } after)
        {
            var on = new CFWornMagicBeganEvent(after);
            OnChokerWorn(ent, ref on);
        }
    }

    [SubscribeLocalEvent]
    private void OnChokerExamined(Entity<CFWornLanguagesComponent> ent, ref ExaminedEvent args)
    {
        var names = new List<string>();
        foreach (var language in ent.Comp.Languages)
        {
            names.Add(Loc.GetString(_prototypes.Index(language).Name));
        }

        args.PushMarkup(Loc.GetString("cf-choker-examine", ("languages", string.Join(", ", names))));
    }

    #endregion

    #region Retrieval Belt

    [SubscribeLocalEvent]
    private void OnRetrieval(Entity<CFRetrievalActionComponent> action, ref CFRetrievalActionEvent args)
    {
        if (args.Handled
            || CFWornMagicComponent.ItemOf(EntityManager, action) is not { } item
            || !TryComp(item, out CFRetrievalBeltComponent? belt))
        {
            return;
        }

        args.Handled = action.Comp.Store
            ? TryStore((item, belt), args.Performer)
            : TryRetrieve((item, belt), args.Performer);
    }

    public bool TryStore(Entity<CFRetrievalBeltComponent> belt, EntityUid user)
    {
        var space = _containers.EnsureContainer<Container>(belt, CFRetrievalBeltComponent.Container);
        string? why = null;
        if (!_hands.TryGetActiveItem(user, out var held))
            why = "cf-retrieval-nothing-held";
        else if (space.ContainedEntities.Count >= belt.Comp.Limit)
            why = "cf-retrieval-full";
        else if (!_containers.CanInsert(held.Value, space))
            why = "cf-retrieval-too-big";
        else if (!_hands.TryDropIntoContainer(user, held.Value, space, checkActionBlocker: false))
            why = "cf-retrieval-too-big";

        if (why != null)
        {
            _popup.PopupEntity(Loc.GetString(why), user, user);
            return false;
        }

        belt.Comp.Next = held;
        _audio.PlayPvs(Vanish, user);
        return true;
    }

    public bool TryRetrieve(Entity<CFRetrievalBeltComponent> belt, EntityUid user)
    {
        var space = _containers.EnsureContainer<Container>(belt, CFRetrievalBeltComponent.Container);
        if (space.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-retrieval-empty"), user, user);
            return false;
        }

        var item = belt.Comp.Next is { } next && space.Contains(next) ? next : space.ContainedEntities[^1];
        if (!_hands.TryGetEmptyHand(user, out _) || !_containers.Remove(item, space))
        {
            _popup.PopupEntity(Loc.GetString("cf-act-needs-free-hand"), user, user);
            return false;
        }

        belt.Comp.Next = null;
        _hands.TryPickupAnyHand(user, item, checkActionBlocker: false);
        _audio.PlayPvs(Vanish, user);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnBeltVerbs(Entity<CFRetrievalBeltComponent> belt, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || belt.Comp.Limit < 2)
            return;

        foreach (var item in _containers.EnsureContainer<Container>(belt, CFRetrievalBeltComponent.Container).ContainedEntities)
        {
            var next = item;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-retrieval-verb-next", ("item", Name(item))),
                IconEntity = GetNetEntity(item),
                Act = () => belt.Comp.Next = next,
            });
        }
    }

    [SubscribeLocalEvent]
    private void OnBeltExamined(Entity<CFRetrievalBeltComponent> belt, ref ExaminedEvent args)
    {
        foreach (var item in _containers.EnsureContainer<Container>(belt, CFRetrievalBeltComponent.Container).ContainedEntities)
        {
            args.PushMarkup(Loc.GetString("cf-retrieval-examine", ("item", Name(item))));
        }
    }

    #endregion

    #region Collar of the Shifting Spider

    /// <summary>The rules' "you roll initiative": the first attack made or taken after a quiet spell.</summary>
    [SubscribeLocalEvent]
    private void OnFight(Entity<CFCollaredComponent> wearer, ref CFFightStartedEvent args)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(wearer.Owner))
        {
            if (!HasComp<CFElixirCollarComponent>(item)
                || CompOrNull<CFWornMagicComponent>(item)?.Wearer != wearer.Owner
                || !_slots.TryGetSlot(item, CFElixirCollarComponent.Slot, out var slot)
                || slot.Item is not { } elixir
                || !TryComp(elixir, out CFAlchemicalItemComponent? alchemical))
            {
                continue;
            }

            _popup.PopupEntity(Loc.GetString("cf-collar-injects", ("elixir", Name(elixir))), wearer, wearer);
            _audio.PlayPvs(InjectSound, wearer);
            _slots.TryEject(item, slot, null, out _, excludeUserAudio: true);
            _alchemy.Inject((elixir, alchemical), wearer);
            _effects.DealDamage(wearer, wearer, 1, "Piercing", critical: false);
            return;
        }
    }

    #endregion

    #region Aeon stone and cloak

    [SubscribeLocalEvent]
    private void OnAboutToDie(Entity<CFDeathDelayedComponent> wearer, ref CFAboutToDieEvent args)
    {
        // Only dying itself: a death effect is not put off.
        if (args.Cancelled || !TryComp(wearer, out CFCombatantComponent? combat) || combat.Dying <= 0)
            return;

        foreach (var item in _inventory.GetHandOrInventoryEntities(wearer.Owner))
        {
            if (!TryComp(item, out CFDelayingStoneComponent? stone) || CompOrNull<CFWornMagicComponent>(item)?.Wearer != wearer.Owner)
                continue;

            args.Cancelled = true;
            _dying.HoldAtDeathsDoor(wearer, combat);
            _popup.PopupEntity(Loc.GetString("cf-delaying-stone", ("name", Name(wearer))), wearer, PopupType.LargeCaution);
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/glass_crack1.ogg"), wearer);
            var slot = _containers.TryGetContainingContainer((item, null, null), out var worn) ? worn.ID : null;
            var dull = SpawnAtPosition(stone.Into, Transform(wearer).Coordinates);
            if (slot != null)
            {
                _inventory.TryUnequip(wearer, slot, silent: true, force: true);
                _inventory.TryEquip(wearer, dull, slot, silent: true, force: true);
            }

            QueueDel(item);
            return;
        }
    }

    [SubscribeLocalEvent]
    private void OnBurnt(Entity<CFVolatileClothComponent> wearer, ref CFDamagedEvent args)
    {
        if (args.DamageType != "Fire" || args.Persistent || args.Amount <= 0 || _bonuses.HasPersistent(wearer, "Fire"))
            return;

        _popup.PopupEntity(Loc.GetString("cf-immolation-lights"), wearer, PopupType.MediumCaution);
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/lightburn.ogg"), wearer);
        _bonuses.AddPersistent(wearer, "Fire", 1, 10, 0, null);
    }

    #endregion

    #region Shadow Signet

    [SubscribeLocalEvent]
    private void OnSignetVerbs(Entity<CFWornMagicComponent> ring, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract
            || ring.Comp.Wearer != args.User
            || !ring.Comp.WearerHas.ContainsKey("CFShadowSignetWearer")
            || !TryComp(args.User, out CFShadowSignetWearerComponent? signet))
        {
            return;
        }

        foreach (var defense in new[] { CFDefenseType.ArmorClass, CFDefenseType.Fortitude, CFDefenseType.Reflex })
        {
            var against = defense;
            args.Verbs.Add(new Verb
            {
                Category = new VerbCategory("cf-signet-verb", null),
                Text = Loc.GetString($"cf-signet-{defense.ToString().ToLowerInvariant()}"),
                Disabled = signet.Against == defense,
                Act = () => signet.Against = against,
            });
        }
    }

    #endregion

    #region The chest that is a key

    [SubscribeLocalEvent]
    private void OnChestClosed(Entity<CFKeyChestComponent> chest, ref StorageAfterCloseEvent args)
    {
        if (args.User is not { } user || !TryComp(chest, out EntityStorageComponent? storage))
            return;

        var tenths = 0;
        foreach (var inside in storage.Contents.ContainedEntities)
        {
            // Somebody in there, or a thing nobody could carry.
            if (HasComp<MobStateComponent>(inside) || !HasComp<ItemComponent>(inside))
                return;

            tenths += _bulk.ItemAndContentsTenths(inside);
        }

        if (tenths > chest.Comp.MaxBulk * 10)
        {
            _popup.PopupEntity(Loc.GetString("cf-key-chest-too-full"), chest, user);
            return;
        }

        var key = SpawnAtPosition(chest.Comp.Key, Transform(chest).Coordinates);
        var space = _containers.EnsureContainer<Container>(key, CFChestKeyComponent.Container);
        foreach (var inside in new List<EntityUid>(storage.Contents.ContainedEntities))
        {
            _containers.Insert(inside, space, force: true);
        }

        _audio.PlayPvs(Vanish, key);
        _popup.PopupEntity(Loc.GetString("cf-key-chest-closes"), user, user);
        _hands.TryPickupAnyHand(user, key);
        QueueDel(chest);
    }

    [SubscribeLocalEvent]
    private void OnKeyUsed(Entity<CFChestKeyComponent> key, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_toys.InFront(args.User) is not { } where || !_actions.TrySpendActions(args.User, 1))
            return;

        var chest = SpawnAttachedTo(key.Comp.Chest, where);
        foreach (var inside in new List<EntityUid>(_containers.EnsureContainer<Container>(key, CFChestKeyComponent.Container).ContainedEntities))
        {
            _storage.Insert(inside, chest);
        }

        _audio.PlayPvs(Vanish, where);
        QueueDel(key);
    }

    #endregion

    #region Eternal Eruption

    private void Reform(Entity<CFReformsComponent> bead, EntityUid thrower, TimeSpan now)
    {
        if (TerminatingOrDeleted(thrower))
        {
            bead.Comp.Thrower = null;
            QueueDel(bead);
            return;
        }

        var space = _containers.EnsureContainer<Container>(thrower, CFReformsComponent.Container);
        if (!space.Contains(bead))
        {
            bead.Comp.At = now + TimeSpan.FromSeconds(bead.Comp.Seconds);
            _containers.Insert(bead.Owner, space, force: true);
            return;
        }

        if (now < bead.Comp.At)
            return;

        bead.Comp.Thrower = null;
        if (TryComp(bead, out CFThrownBlastComponent? blast))
            blast.Spent = false;

        _containers.Remove(bead.Owner, space);
        _hands.TryPickupAnyHand(thrower, bead);
        _popup.PopupEntity(Loc.GetString("cf-eruption-reforms", ("item", Name(bead))), thrower, thrower);
        _audio.PlayPvs(Vanish, thrower);
    }

    #endregion
}
