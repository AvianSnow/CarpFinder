using Content.Server.CF.Items;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Locks;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Alchemy;

/// <summary>Puts oils on things (<see cref="CFOilComponent"/>), and takes them off as they dry.</summary>
public sealed partial class CFOilSystem : EntitySystem
{
    /// <summary>How long red hands stay red: a day in the book, and half an hour here.</summary>
    private static readonly TimeSpan StainLasts = TimeSpan.FromMinutes(30);

    private static readonly SoundPathSpecifier PourSound = new("/Audio/Effects/Fluids/slosh.ogg");

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFEncumbranceSystem _bulk = default!;
    [Dependency] private CFPsiSystem _psi = default!;
    [Dependency] private CFRuneSystem _runes = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFSpellItemServerSystem _spellItems = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private LockSystem _locks = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    #region Putting it on

    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<CFOilComponent> oil, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        args.Handled = true;
        TryApply(args.User, oil, target);
    }

    /// <summary>A locked chest takes any click with an item as something to store, so oil for its lock comes first.</summary>
    [SubscribeLocalEvent]
    private void OnBeforeInteract(Entity<CFOilComponent> oil, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || oil.Comp.Use != CFOilUse.Lock || args.Target is not { } target || Refusal(oil, target) != null)
            return;

        args.Handled = true;
        TryApply(args.User, oil, target);
    }

    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<CFOilComponent> oil, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryApply(args.User, oil, Handy(args.User, oil));
    }

    /// <summary>What the oil goes on with nothing pointed at: the user, what is in the other hand, or the armor worn.</summary>
    private EntityUid? Handy(EntityUid user, Entity<CFOilComponent> oil)
    {
        if (oil.Comp.Use == CFOilUse.Creature)
            return user;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (held != oil.Owner && Refusal(oil, held) == null)
                return held;
        }

        return oil.Comp.Use == CFOilUse.WeaponOrArmor && _armor.TryGetWornArmor(user, out var armor) ? armor.Owner : null;
    }

    /// <summary>Why the oil does nothing for this, as a locale id, or null when it does.</summary>
    public string? Refusal(Entity<CFOilComponent> oil, EntityUid target)
    {
        var weapon = CompOrNull<CFWeaponComponent>(target);
        switch (oil.Comp.Use)
        {
            case CFOilUse.Creature:
                return !HasComp<MobStateComponent>(target) ? "cf-oil-needs-creature"
                    : oil.Comp.VoidHealed && !CFVitalEnergies.Heals(EntityManager, target, CFVitalEnergy.Void) ? "cf-oil-needs-undead"
                    : null;
            case CFOilUse.Weapon:
            case CFOilUse.WeaponOrArmor:
                if (oil.Comp.Use == CFOilUse.WeaponOrArmor && HasComp<CFArmorComponent>(target))
                    return null;

                if (weapon == null || weapon.Group == CFWeaponGroup.Bomb)
                    return oil.Comp.Use == CFOilUse.Weapon ? "cf-oil-needs-weapon" : "cf-oil-needs-weapon-or-armor";

                if (KindOf(oil)?.Group != null && HasComp<CFRangedWeaponComponent>(target))
                    return "cf-oil-needs-melee";

                if ((KindOf(oil)?.Rune ?? oil.Comp.Coat?.Rune) is not { } id || !_prototypes.TryIndex(id, out var rune))
                    return null;

                if (!_runes.Suits(target, rune))
                    return "cf-oil-wrong-weapon";

                return CompOrNull<CFWeaponRunesComponent>(target)?.Property.Contains(id) == true ? "cf-oil-has-rune" : null;
            case CFOilUse.Item:
                return !HasComp<ItemComponent>(target) ? "cf-oil-needs-item"
                    : _bulk.ItemTenths(target) > CFBulk.ToTenths(oil.Comp.MaxBulk) ? "cf-oil-too-big"
                    : null;
            case CFOilUse.Damaged:
                return TryComp(target, out CFShieldComponent? shield) && shield.CurrentHp < shield.MaxHp
                       || TryComp(target, out CFWandComponent? wand) && wand.Broken && !HasComp<CFSpentSpellItemComponent>(target)
                       || TryComp(target, out CFThievesToolkitComponent? tools) && tools.Broken
                    ? null
                    : "cf-oil-not-broken";
            case CFOilUse.Lock:
                return HasComp<CFLockComponent>(target) && _locks.IsLocked(target) ? null : "cf-oil-needs-lock";
            case CFOilUse.Snakelike:
                return IsSnakelike(target, weapon) ? null : "cf-oil-needs-snake";
            default:
                return "cf-oil-needs-item";
        }
    }

    /// <summary>A stick, a whip, a belt or a scarf.</summary>
    private bool IsSnakelike(EntityUid target, CFWeaponComponent? weapon)
    {
        if (!HasComp<ItemComponent>(target) || HasComp<MobStateComponent>(target))
            return false;

        if (weapon != null)
            return weapon.Group is CFWeaponGroup.Spear or CFWeaponGroup.Polearm or CFWeaponGroup.Club or CFWeaponGroup.Flail;

        return TryComp(target, out ClothingComponent? clothing) && (clothing.Slots & (SlotFlags.BELT | SlotFlags.NECK)) != 0;
    }

    private static CFOilKind? KindOf(Entity<CFOilComponent> oil)
    {
        var kinds = oil.Comp.Kinds;
        return kinds.Count == 0 ? null : kinds[Math.Clamp(oil.Comp.Kind, 0, kinds.Count - 1)];
    }

    /// <summary>Puts it on for 1 action and uses up the bottle, or says why not and costs nothing.</summary>
    public bool TryApply(EntityUid user, Entity<CFOilComponent> oil, EntityUid? on)
    {
        if (TerminatingOrDeleted(oil) || EntityManager.IsQueuedForDeletion(oil))
            return false;

        if (on is not { } target || TerminatingOrDeleted(target))
        {
            _popup.PopupEntity(Loc.GetString("cf-oil-needs-target"), user, user);
            return false;
        }

        if (Refusal(oil, target) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), user, user);
            return false;
        }

        if (!_pool.TrySpendActions(user, 1))
            return false;

        Apply(user, oil, target);
        _audio.PlayPvs(PourSound, user);
        QueueDel(oil);
        return true;
    }

    private void Apply(EntityUid user, Entity<CFOilComponent> oil, EntityUid target)
    {
        switch (oil.Comp.Use)
        {
            case CFOilUse.Creature:
                _popup.PopupEntity(Loc.GetString("cf-oil-skin", ("oil", oil.Owner)), target, target);
                RunOn(user, oil, target);
                return;
            case CFOilUse.Damaged:
                if (TryComp(target, out CFShieldComponent? shield))
                    _shields.ChangeHitPoints(user, (target, shield), oil.Comp.Mends);

                if (TryComp(target, out CFWandComponent? wand))
                    _spellItems.Mend((target, wand), CFDegree.Success);

                if (TryComp(target, out CFThievesToolkitComponent? tools))
                {
                    tools.Broken = false;
                    Dirty(target, tools);
                }

                _popup.PopupEntity(Loc.GetString("cf-oil-mends", ("item", target)), user, user);
                return;
            case CFOilUse.Lock:
                var wet = EnsureComp<CFOiledLockComponent>(target);
                wet.Bonus = oil.Comp.LockBonus;
                wet.Forgave = false;
                wet.Until = _timing.CurTime + TimeSpan.FromSeconds(oil.Comp.Seconds);
                _popup.PopupEntity(Loc.GetString("cf-oil-lock"), target, user);
                return;
            case CFOilUse.Snakelike:
                TurnToSnake(user, oil, target);
                return;
        }

        if (oil.Comp.Coat is not { } coat)
            return;

        var kind = KindOf(oil);
        var on = EnsureComp<CFOiledComponent>(target);
        on.Potency = coat.Potency;
        on.Striking = coat.Striking;
        on.Resilient = coat.Resilient;
        on.Rune = kind?.Rune ?? coat.Rune;
        on.Group = kind?.Group;
        on.Weightless = coat.Weightless;
        on.Reveals = coat.Reveals;
        on.Stains = coat.Stains;
        on.Oil = Name(oil);
        on.By = user;
        on.Until = _timing.CurTime + TimeSpan.FromSeconds(oil.Comp.Seconds);
        Dirty(target, on);
        RefreshArmor(target);
        _popup.PopupEntity(Loc.GetString("cf-oil-coats", ("item", target)), user, user);
        _vfx.Targeted(user, oil);
        RunOn(user, oil, user);
    }

    private void RunOn(EntityUid user, Entity<CFOilComponent> oil, EntityUid target)
    {
        if (oil.Comp.Effects.Count > 0)
            _effects.Run(oil.Comp.Effects, _effects.BuildArgs(oil, user, target, Transform(target).Coordinates, null, out _));
    }

    /// <summary>Armor's Armor Class is worked out as it is put on, so whoever wears it is counted again.</summary>
    private void RefreshArmor(EntityUid item)
    {
        if (HasComp<CFArmorComponent>(item) && _containers.TryGetContainingContainer((item, null, null), out var worn))
            _armor.Refresh(worn.Owner);
    }

    [SubscribeLocalEvent]
    private void OnKindVerbs(Entity<CFOilComponent> oil, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || oil.Comp.Kinds.Count < 2)
            return;

        for (var i = 0; i < oil.Comp.Kinds.Count; i++)
        {
            var at = i;
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(oil.Comp.Kinds[i].Name),
                Category = Kinds,
                Disabled = oil.Comp.Kind == i,
                Act = () => oil.Comp.Kind = at,
            });
        }
    }

    private static readonly VerbCategory Kinds = new("cf-oil-kinds", null);

    [SubscribeLocalEvent]
    private void OnExamineBottle(Entity<CFOilComponent> oil, ref ExaminedEvent args)
    {
        if (KindOf(oil) is { } kind)
            args.PushMarkup(Loc.GetString("cf-oil-examine-kind", ("kind", Loc.GetString(kind.Name))));
    }

    #endregion

    #region While it is on

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var oiled = EntityQueryEnumerator<CFOiledComponent>();
        while (oiled.MoveNext(out var uid, out var oil))
        {
            if (now >= oil.Until)
                Dry(uid);
        }

        var locks = EntityQueryEnumerator<CFOiledLockComponent>();
        while (locks.MoveNext(out var uid, out var oil))
        {
            if (now >= oil.Until)
                RemCompDeferred<CFOiledLockComponent>(uid);
        }

        var hands = EntityQueryEnumerator<CFStainedHandsComponent>();
        while (hands.MoveNext(out var uid, out var stain))
        {
            if (now >= stain.Until)
                RemCompDeferred<CFStainedHandsComponent>(uid);
        }
    }

    public void Dry(EntityUid item)
    {
        if (RemComp<CFOiledComponent>(item))
            RefreshArmor(item);
    }

    [SubscribeLocalEvent]
    private void OnExamineOiled(Entity<CFOiledComponent> item, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-oil-examine", ("oil", item.Comp.Oil)));
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFOiledComponent> weapon, ref CFStrikeResolvedEvent args)
    {
        if (!weapon.Comp.Reveals || !args.Degree.IsSuccess() || args.Damage <= 0 || !HasComp<CFCombatantComponent>(args.Target))
            return;

        _psi.Beacon(args.Target);
        _popup.PopupEntity(Loc.GetString("cf-oil-reveals"), args.Target, PopupType.Medium);
        _vfx.Targeted(args.Target, weapon);
        weapon.Comp.Until = TimeSpan.Zero;
    }

    [SubscribeLocalEvent]
    private void OnTaken(Entity<CFOiledComponent> item, ref GotEquippedHandEvent args)
    {
        if (!item.Comp.Stains || args.User == item.Comp.By)
            return;

        EnsureComp<CFStainedHandsComponent>(args.User).Until = _timing.CurTime + StainLasts;
        _popup.PopupEntity(Loc.GetString("cf-oil-stained"), args.User, args.User, PopupType.MediumCaution);
    }

    [SubscribeLocalEvent]
    private void OnExamineStained(Entity<CFStainedHandsComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("cf-oil-stained-examine"));
    }

    #endregion

    #region Serpent oil

    private void TurnToSnake(EntityUid user, Entity<CFOilComponent> oil, EntityUid item)
    {
        if (oil.Comp.Snake is not { } prototype)
            return;

        var request = new CFSummonRequestEvent(user, prototype, _transform.GetMoverCoordinates(item), oil.Comp.Seconds, 1, 15);
        RaiseLocalEvent(ref request);
        if (request.Summoned is not { } snake)
            return;

        EnsureComp<CFFalseSnakeComponent>(snake);
        var inside = _containers.EnsureContainer<Container>(snake, CFFalseSnakeComponent.Container);
        _containers.Insert(item, inside, force: true);
        _popup.PopupEntity(Loc.GetString("cf-oil-snake", ("item", item)), snake, PopupType.Medium);
    }

    /// <summary>Slain, sent back or out of time, it leaves what it was, unharmed.</summary>
    [SubscribeLocalEvent]
    private void OnSnakeGone(Entity<CFFalseSnakeComponent> snake, ref EntityTerminatingEvent args)
    {
        if (_containers.TryGetContainer(snake, CFFalseSnakeComponent.Container, out var inside)
            && Transform(snake).MapUid is { } map && !TerminatingOrDeleted(map))
        {
            _containers.EmptyContainer(inside, force: true, _transform.GetMoverCoordinates(snake));
        }
    }

    #endregion
}
