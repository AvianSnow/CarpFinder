using System.Linq;
using Content.Server.CF.Character;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Items;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.CombatMode;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.CF.Items;

/// <summary>Property runes with a rule of their own: returning, shifting, authorized, swallow-spike, advancing, conducting.</summary>
public sealed partial class CFRuneEffectSystem : EntitySystem
{
    private static readonly SoundPathSpecifier ReturnSound = new("/Audio/Weapons/punchmiss.ogg");
    private static readonly SoundPathSpecifier NeedleSound = new("/Audio/Weapons/bladeslice.ogg");
    private static readonly SoundPathSpecifier ShiftSound = new("/Audio/Items/ratchet.ogg");
    private static readonly HashSet<string> Energies = new() { "Acid", "Cold", "Electricity", "Fire", "Sonic", "Force", "Vitality", "Void" };

    private static readonly ProtoId<TagPrototype> MagicalTag = "CFMagical";

    private static readonly TimeSpan ReturnAfter = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan ConductFor = TimeSpan.FromSeconds(6);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFIdentifySystem _identify = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFRuneMagicSystem _magic = default!;
    [Dependency] private CFRuneSystem _runes = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;

    private List<EntityPrototype>? _shapes;

    #region Returning

    [SubscribeLocalEvent]
    private void OnThrown(Entity<CFWeaponRunesComponent> weapon, ref ThrownEvent args)
    {
        // Out of a fight it is only being tossed to someone.
        if (args.User is not { } thrower || !_combat.IsInCombatMode(thrower) || !Returns(weapon))
            return;

        var flight = EnsureComp<CFReturningFlightComponent>(weapon);
        flight.Thrower = thrower;
        flight.At = TimeSpan.Zero;
    }

    private bool Returns(EntityUid weapon) => _weapons.PropertyRunes(weapon).Any(rune => rune.ID == "Returning");

    [SubscribeLocalEvent]
    private void OnFlightOver(Entity<CFReturningFlightComponent> weapon, ref StopThrowEvent args)
    {
        weapon.Comp.At = _timing.CurTime + ReturnAfter;
    }

    private void ComeBack(Entity<CFReturningFlightComponent> weapon)
    {
        var thrower = weapon.Comp.Thrower;
        RemComp<CFReturningFlightComponent>(weapon);

        // Someone has caught it, or nobody is there to come back to.
        if (_containers.IsEntityInContainer(weapon)
            || TerminatingOrDeleted(thrower)
            || Transform(thrower).MapID != Transform(weapon).MapID)
        {
            return;
        }

        if (TryComp(weapon, out EmbeddableProjectileComponent? embedded))
            _projectiles.EmbedDetach(weapon, embedded);

        _transform.SetCoordinates(weapon, Transform(thrower).Coordinates);
        _transform.AttachToGridOrMap(weapon);
        _audio.PlayPvs(ReturnSound, thrower);
        if (_mobs.IsAlive(thrower))
            _hands.TryPickupAnyHand(thrower, weapon, checkActionBlocker: false, animate: false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CFReturningFlightComponent>();
        while (query.MoveNext(out var uid, out var flight))
        {
            if (flight.At != TimeSpan.Zero && _timing.CurTime >= flight.At)
                ComeBack((uid, flight));
        }
    }

    #endregion

    #region Authorized

    [SubscribeLocalEvent]
    private void OnTakenUp(Entity<CFAuthorizedWeaponComponent> weapon, ref GotEquippedHandEvent args)
    {
        if (!HasComp<CFCombatantComponent>(args.User))
            return;

        if (weapon.Comp.Wielder is not { } owner)
        {
            weapon.Comp.Wielder = args.User;
            _popup.PopupEntity(Loc.GetString("cf-rune-authorized-owner"), args.User, args.User);
            return;
        }

        if (owner == args.User || !_weapons.TryStats(weapon, out var stats) || !_weapons.PropertyRunes(weapon).Any(rune => rune.ID == CFAuthorizedWeaponComponent.Rune))
            return;

        var dice = Math.Max(1, stats.DamageDice);
        _popup.PopupEntity(Loc.GetString("cf-rune-authorized-needles", ("weapon", weapon.Owner)), args.User, args.User, PopupType.MediumCaution);
        _audio.PlayPvs(NeedleSound, args.User);
        _effects.DealDamage(args.User, args.User, _effects.Roll(dice, 8, 0), "Piercing", critical: false);
        _bonuses.AddPersistent(args.User, "Bleed", dice, 4, 0, args.User);
    }

    #endregion

    #region Armor

    [SubscribeLocalEvent]
    private void OnGrabbed(Entity<CFSwallowSpikeComponent> ent, ref CFGrabbedEvent args)
    {
        if (args.Grabber == ent.Owner
            || !TryComp(args.Grabber, out CFCombatantComponent? grabber)
            || !TryComp(ent, out CFCombatOptionsComponent? options)
            || !CFReactions.CanSpend(options, CFReactions.Granted))
        {
            return;
        }

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(ent, options);
        _popup.PopupEntity(Loc.GetString("cf-rune-spikes"), ent, PopupType.Medium);
        _audio.PlayPvs(NeedleSound, ent);

        // The armor attacks, not its wearer: its own modifier, and no multiple attack penalty.
        var ac = grabber.ArmorClass + _conditions.ArmorClassModifier(args.Grabber);
        var degree = CFDegrees.DegreeOfSuccess(_random.Next(1, 21), ent.Comp.Attack, ac);
        if (!degree.IsSuccess())
            return;

        var critical = degree == CFDegree.CriticalSuccess;
        _effects.DealDamage(ent, args.Grabber, _effects.Roll(ent.Comp.Dice, ent.Comp.Die, 0) * (critical ? 2 : 1), "Piercing", critical, magical: true);
    }

    [SubscribeLocalEvent]
    private void OnSlain(ref CFCreatureSlainEvent args)
    {
        if (!TryComp(args.Killer, out CFAdvancingComponent? advancing))
            return;

        _reactions.CoverSteps(args.Killer, advancing.Seconds);
        _popup.PopupEntity(Loc.GetString("cf-rune-advancing"), args.Killer, args.Killer);
    }

    [SubscribeLocalEvent]
    private void OnCast(Entity<CFConductorComponent> ent, ref CFSpellCastEvent args)
    {
        if (_vfx.DamageType(args.Spell) is not { } type || !Energies.Contains(type))
            return;

        ent.Comp.DamageType = type;
        ent.Comp.Until = _timing.CurTime + ConductFor;
        _popup.PopupEntity(Loc.GetString("cf-rune-conducting", ("type", type.ToLowerInvariant())), ent, ent);
    }

    #endregion

    #region Shifting

    [SubscribeLocalEvent]
    private void OnWeaponVerbs(Entity<CFWeaponRunesComponent> weapon, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !_hands.IsHolding(user, weapon) || !Shifts(weapon))
            return;

        foreach (var shape in Shapes(weapon))
        {
            args.Verbs.Add(new Verb
            {
                Category = ShiftCategory,
                Text = shape.Name,
                Act = () => TryShift(weapon, user, shape.ID),
            });
        }
    }

    private static readonly VerbCategory ShiftCategory = new("cf-rune-shift-category", null);

    private bool Shifts(EntityUid weapon) => _weapons.PropertyRunes(weapon).Any(rune => rune.ID == "Shifting");

    /// <summary>The plain melee weapons this one can become: any that take as many hands. None if it is more than a plain weapon itself.</summary>
    public IEnumerable<EntityPrototype> Shapes(EntityUid weapon)
    {
        if (MetaData(weapon).EntityPrototype is not { } own || !TryComp(weapon, out CFWeaponComponent? data) || !IsPlain(own))
            yield break;

        if (_shapes == null)
        {
            _shapes = _prototypes.EnumeratePrototypes<EntityPrototype>().Where(IsPlain).ToList();
            _shapes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        }

        foreach (var shape in _shapes)
        {
            if (shape.ID != own.ID && shape.TryComp(out CFWeaponComponent? other, Factory) && other.Hands == data.Hands)
                yield return shape;
        }
    }

    [SubscribeLocalEvent]
    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _shapes = null;
    }

    /// <summary>A mundane melee weapon that anyone can buy, with nothing to it but its shape.</summary>
    private bool IsPlain(EntityPrototype proto)
    {
        return !proto.Abstract
               && proto.ID.StartsWith("CF")
               && !proto.ID.Contains("Test")
               && proto.TryComp(out CFWeaponComponent? weapon, Factory)
               && !weapon.Improvised
               && weapon.Group is not (CFWeaponGroup.Bomb or CFWeaponGroup.Shield)
               && proto.HasComp<CFMeleeWeaponComponent>(Factory)
               && !proto.HasComp<CFRangedWeaponComponent>(Factory)
               && !proto.HasComp<CFShieldComponent>(Factory)
               && !proto.HasComp<CFWornMagicComponent>(Factory)
               && !proto.HasComp<CFImplementComponent>(Factory)
               && proto.TryComp(out CFItemPriceComponent? price, Factory)
               && price is { Copper: > 0, LootOnly: false }
               && (!proto.TryComp(out CFItemComponent? item, Factory) || item is { Level: 0, Rarity: CFRarity.Common })
               && (!proto.TryComp(out CFTraitComponent? traits, Factory) || !traits.HasTrait("Magical"))
               && (!proto.TryComp(out TagComponent? tags, Factory) || !_tags.HasTag(tags, MagicalTag));
    }

    /// <summary>Something is fixed to it or in it, beyond the actions its own runes lend.</summary>
    private bool HoldsSomething(EntityUid weapon)
    {
        if (!TryComp(weapon, out ContainerManagerComponent? containers))
            return false;

        foreach (var container in _containers.GetAllContainers(weapon, containers))
        {
            if (container.ID != ActionsContainerComponent.ContainerId && container.ContainedEntities.Count > 0)
                return true;
        }

        return false;
    }

    /// <summary>1 action: the weapon in hand becomes another, with its runes.</summary>
    public bool TryShift(EntityUid weapon, EntityUid user, EntProtoId shape)
    {
        if (TerminatingOrDeleted(weapon)
            || !_hands.IsHolding(user, weapon, out var hand)
            || !Shifts(weapon)
            || !Shapes(weapon).Any(other => other.ID == shape.Id)
            || !TryComp(weapon, out CFWeaponRunesComponent? runes))
        {
            return false;
        }

        // An implement fixed to it would be lost with the old shape.
        if (HoldsSomething(weapon))
        {
            _popup.PopupEntity(Loc.GetString("cf-rune-shift-holds"), user, user);
            return false;
        }

        var copy = Spawn(shape, _transform.GetMapCoordinates(user));
        if (runes.Property.Any(id => _prototypes.TryIndex(id, out var rune) && !_runes.Suits(copy, rune)))
        {
            Del(copy);
            _popup.PopupEntity(Loc.GetString("cf-rune-shift-unfit"), user, user);
            return false;
        }

        if (!_actions.TrySpendActions(user, 1))
        {
            Del(copy);
            return false;
        }

        var kind = _identify.KindOf(weapon);
        var etched = EnsureComp<CFWeaponRunesComponent>(copy);
        etched.Potency = runes.Potency;
        etched.Striking = runes.Striking;
        etched.Property = new List<ProtoId<CFPropertyRunePrototype>>(runes.Property);
        Dirty(copy, etched);

        if (TryComp(weapon, out CFAuthorizedWeaponComponent? authorized))
            EnsureComp<CFAuthorizedWeaponComponent>(copy).Wielder = authorized.Wielder;

        if (TryComp(weapon, out CFRuneCooldownsComponent? cooldowns))
            EnsureComp<CFRuneCooldownsComponent>(copy).ReadyAt = new Dictionary<string, TimeSpan>(cooldowns.ReadyAt);

        EnsureComp<CFShiftedWeaponComponent>(copy).Copper = CompOrNull<CFShiftedWeaponComponent>(weapon)?.Copper
                                                            ?? CompOrNull<CFItemPriceComponent>(weapon)?.Copper ?? 0;
        _magic.Refresh(copy);

        // Whoever knew the weapon still does.
        if (TryComp(user, out CFMagicKnowledgeComponent? knowledge) && knowledge.Known.ContainsKey(kind))
        {
            knowledge.Known[_identify.KindOf(copy)] = _identify.KindOf(copy);
            Dirty(user, knowledge);
        }

        Del(weapon);
        _hands.TryPickup(user, copy, hand, checkActionBlocker: false, animate: false);
        _audio.PlayPvs(ShiftSound, user);
        _popup.PopupEntity(Loc.GetString("cf-rune-shifted", ("weapon", copy)), user, user);
        return true;
    }

    #endregion
}
