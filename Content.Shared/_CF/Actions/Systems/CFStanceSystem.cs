using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Character;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Actions;

/// <summary>
/// Stances: one at a time, and another stance action has to wait a round. A stance ends when the creature is knocked out,
/// when its requirement stops being met, when another stance action is used, or when the creature uses the same action to
/// Dismiss it. There are no encounters in real time, so one does not end by itself when a fight is over.
/// </summary>
public sealed partial class CFStanceSystem : EntitySystem
{
    /// <summary>What a stance's bonuses are filed under. Anything added under it ends with the stance.</summary>
    public const string BonusSource = "stance";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    /// <summary>The stance the creature is in, or null.</summary>
    public CFStanceComponent? Current(EntityUid user)
    {
        if (!TryComp(user, out CFActiveStanceComponent? active)
            || active.Stance is not { } id
            || !_prototypes.TryIndex(id, out var proto))
        {
            return null;
        }

        return proto.TryComp<CFStanceComponent>(out var stance, Factory) ? stance : null;
    }

    public bool MeetsRequirements(EntityUid user, CFStanceComponent stance)
    {
        return Unmet(user, stance) == null;
    }

    /// <summary>The locale id saying what the stance needs and the creature lacks, or null when it has it all.</summary>
    public string? Unmet(EntityUid user, CFStanceComponent stance)
    {
        if (stance.RequiresUnarmored
            && _armor.TryGetWornArmor(user, out var armor)
            && armor.Comp.Category != CFArmorCategory.Unarmored)
        {
            return "cf-stance-needs-unarmored";
        }

        if (stance.RequiresRangedWeapon && !Holding<CFRangedWeaponComponent>(user))
            return "cf-stance-needs-ranged";

        if (stance.RequiresMeleeWeapon && !Holding<CFMeleeWeaponComponent>(user))
            return "cf-stance-needs-melee";

        if (stance.RequiresDuelingWeapon && !TryDuelingWeapon(user, out _))
            return "cf-disarming-needs-weapon";

        if (stance.RequiresHaft && !TryHaftWeapon(user, out _))
            return "cf-haft-striker-grip";

        if (stance.RequiresFreeHand && _hands.CountFreeHands(user) == 0)
            return "cf-stance-needs-free-hand";

        if (stance.RequiresShield && !_shields.TryGetUsableShield(user, out _))
            return "cf-stance-needs-shield";

        return null;
    }

    public bool TryDuelingWeapon(EntityUid user, out EntityUid weapon)
    {
        weapon = default;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (weapon.IsValid() || !HasComp<CFMeleeWeaponComponent>(held)
                || CompOrNull<CFWeaponComponent>(held)?.Hands != CFWeaponHands.One
                || CompOrNull<Content.Shared.Wieldable.Components.WieldableComponent>(held)?.Wielded == true)
                return false;
            weapon = held;
        }
        return weapon.IsValid();
    }

    private bool Holding<T>(EntityUid user) where T : IComponent
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<T>(held))
                return true;
        }

        return false;
    }

    /// <summary>Picking up or letting go of something can end a stance that needs a weapon, a shield or a free hand.</summary>
    [SubscribeLocalEvent]
    private void OnHandEquipped(Entity<CFActiveStanceComponent> ent, ref DidEquipHandEvent args)
    {
        CheckHands(ent);
    }

    [SubscribeLocalEvent]
    private void OnHandUnequipped(Entity<CFActiveStanceComponent> ent, ref DidUnequipHandEvent args)
    {
        CheckHands(ent);
    }

    private void CheckHands(EntityUid user)
    {
        if (_net.IsServer && Current(user) is { } stance && !MeetsRequirements(user, stance))
            Leave(user);
    }

    /// <summary>Ends the creature's stance, if it has one.</summary>
    public void Leave(EntityUid user)
    {
        if (!TryComp(user, out CFActiveStanceComponent? active) || active.Stance == null)
            return;

        End(user, active);
        _popup.PopupEntity(Loc.GetString("cf-stance-leave"), user, user);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFStanceComponent> ent, ref ActionAttemptEvent args)
    {
        var active = CompOrNull<CFActiveStanceComponent>(args.User);

        // Using the stance you are in Dismisses it, and Dismiss is not a stance action.
        if (active?.Stance?.Id == MetaData(ent).EntityPrototype?.ID)
            return;

        if (active != null && _timing.CurTime < active.NextStance)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-stance-too-soon");
            return;
        }

        if (Unmet(args.User, ent.Comp) is { } unmet)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString(unmet);
        }
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFStanceComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer || MetaData(ent).EntityPrototype is not { } proto)
            return;

        var user = args.Performer;
        var active = EnsureComp<CFActiveStanceComponent>(user);
        if (active.Stance?.Id == proto.ID)
        {
            Leave(user);
            return;
        }

        if (_timing.CurTime < active.NextStance || !MeetsRequirements(user, ent.Comp))
        {
            args.Handled = false;
            return;
        }

        End(user, active);
        if (ent.Comp.RequiresHaft)
        {
            active.HaftStrike = _actions.AddAction(user, HaftStrikeId);
            if (active.HaftStrike == null)
            {
                args.Handled = false;
                return;
            }
        }
        active.Stance = proto.ID;
        if (active.InFloodStance)
        {
            var walker = EnsureComp<CFTerrainWalkerComponent>(user);
            active.FloodUntil = _timing.CurTime + TimeSpan.FromMinutes(10);
            // There is no fresh breath to take if already holding one underwater.
            if (walker.Water == CFWaterState.Submerged && walker.AirUntil != default && walker.AirUntil < active.FloodUntil)
                active.FloodUntil = walker.AirUntil;
        }
        active.NextStance = _timing.CurTime + CFBonusSystem.Round;
        Dirty(user, active);

        foreach (var bonus in ent.Comp.Bonuses)
        {
            _bonuses.AddPermanentBonus(user, bonus.Stat, bonus.Type, bonus.Value, skill: bonus.Skill, source: BonusSource,
                label: MetaData(ent).EntityName);
        }

        // Before the refresh, so what a handler adds under BonusSource counts at once.
        var entered = new CFStanceEnteredEvent(proto.ID);
        RaiseLocalEvent(user, ref entered);

        _armor.RefreshArmorClass(user);
        _features.SetActionToggled(user, proto.ID, true);
        _popup.PopupEntity(Loc.GetString("cf-stance-enter", ("name", MetaData(ent).EntityName)), user, user);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFActiveStanceComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (active.InFloodStance && _timing.CurTime >= active.FloodUntil)
                Leave(uid);
        }
    }

    private void End(EntityUid user, CFActiveStanceComponent active)
    {
        if (active.Stance is not { } id)
            return;

        if (active.InFloodStance && TryComp(user, out CFTerrainWalkerComponent? walker)
            && walker.Water == CFWaterState.Submerged && walker.AirUntil > _timing.CurTime)
            walker.AirUntil = _timing.CurTime;
        active.FloodUntil = default;
        active.Stance = null;
        if (active.HaftStrike is { } haft)
        {
            EntityManager.System<CFEffectActionSystem>().EndTwinParry(user);
            active.HaftStrike = null;
            _actions.RemoveAction(user, haft);
        }
        Dirty(user, active);
        _bonuses.RemoveBonusesFrom(user, BonusSource);
        _armor.RefreshArmorClass(user);
        _features.SetActionToggled(user, id, false);
    }

    [SubscribeLocalEvent]
    private void OnMobState(MobStateChangedEvent args)
    {
        if (_net.IsServer && args.NewMobState != MobState.Alive)
            Leave(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnFellAsleep(Entity<CFActiveStanceComponent> ent, ref SleepStateChangedEvent args)
    {
        if (_net.IsServer && args.FellAsleep)
            Leave(ent);
    }

    [SubscribeLocalEvent]
    private void OnPutToSleep(Entity<CFActiveStanceComponent> ent, ref CFPutToSleepEvent args)
    {
        if (_net.IsServer)
            Leave(ent);
    }

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFActiveStanceComponent> ent, ref DidEquipEvent args)
    {
        if (_net.IsServer && Current(ent) is { } stance && !MeetsRequirements(ent, stance))
            Leave(ent);
    }

    /// <summary>Stops the swing before it costs anything. Shots and thrown weapons are stopped in the Strike itself.</summary>
    [SubscribeLocalEvent]
    private void OnAttackAttempt(Entity<CFActiveStanceComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Disarm
            || args.Weapon is not { } weapon
            || weapon.Owner == ent.Owner
            || !HasComp<CFWeaponComponent>(weapon)
            || Current(ent) is not { OnlyStanceStrikes: true })
        {
            return;
        }

        args.Cancel();
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("cf-stance-only-strikes"), ent, ent);
    }
}

/// <summary>Raised on a creature that has just entered a stance, on the server.</summary>
[ByRefEvent]
public readonly record struct CFStanceEnteredEvent(string Stance);
