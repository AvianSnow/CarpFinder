using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Input;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;

namespace Content.Shared.CF.Actions;

/// <summary>
/// Trip, High Jump and Long Jump. They have keys of their own (<see cref="CFKeyFunctions"/>) and no button: Trip goes
/// for the enemy being aimed at, and a jump goes the way the creature faces, as Leap does.
/// </summary>
public sealed partial class CFManeuverSystem
{
    /// <summary>What a High Jump has to beat.</summary>
    public const int HighJumpDc = 30;

    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .Bind(CFKeyFunctions.CFTrip, InputCmdHandler.FromDelegate(session => OnKey(session, CFBasicAction.Trip), handle: false))
            .Bind(CFKeyFunctions.CFHighJump, InputCmdHandler.FromDelegate(session => OnKey(session, CFBasicAction.HighJump), handle: false))
            .Bind(CFKeyFunctions.CFLongJump, InputCmdHandler.FromDelegate(session => OnKey(session, CFBasicAction.LongJump), handle: false))
            .Register<CFManeuverSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<CFManeuverSystem>();
    }

    private void OnKey(ICommonSession? session, CFBasicAction action)
    {
        if (!_net.IsServer || session?.AttachedEntity is not { } user || !HasStats(user))
            return;

        if (action != CFBasicAction.Trip)
        {
            PerformBasic(user, action, null);
            return;
        }

        if (!TryAimedStrikeTarget(user, out var target))
        {
            _popup.PopupEntity(Loc.GetString("cf-act-trip-nobody"), user, user);
            return;
        }

        PerformBasic(user, action, target);
    }

    #region Trip

    /// <summary>A standing target must be within reach of a free hand, a Trip weapon or living hair.</summary>
    public bool CanTrip(EntityUid user, EntityUid target) => CanTrip(user, target, waiveFreeHand: false);

    private bool CanTrip(EntityUid user, EntityUid target, bool waiveFreeHand, int extraReachFeet = 0)
    {
        return CanPrepareTrip(user, target, waiveFreeHand, out var reach) && InReach(user, target, reach + extraReachFeet);
    }

    private bool CanPrepareTrip(EntityUid user, EntityUid target, bool waiveFreeHand, out int reach)
    {
        reach = CFFlanking.DefaultReachFeet;
        if (_conditions.Has(user, CFConditionKind.Restrained) || _conditions.IsProne(target) || !_sizes.CanManeuver(user, target))
            return false;

        var tripWeapon = false;
        if (_hands.TryGetActiveItem(user, out var held) && _weapons.Traits(held.Value).Trip
            && _activities.CanUseManeuverWeapon(held.Value))
        {
            tripWeapon = true;
            reach = _weapons.ReachFeet(held.Value);
        }

        return waiveFreeHand || tripWeapon || _hands.CountFreeHands(user) > 0 || CanUseLivingHair(user);
    }

    /// <summary>Both parts must be legal before spending actions. A two-handed grip waives only the free hand.</summary>
    public bool CanSlamDown(EntityUid user, EntityUid target)
    {
        if (user == target || !HasStats(user) || !HasStats(target) || !IsEnemy(user, target))
            return false;

        if (!_hands.TryGetActiveItem(user, out var item))
            return CanTrip(user, target);

        if (!HasComp<CFMeleeWeaponComponent>(item.Value) || !_weapons.TryStats(item.Value, out _))
            return false;

        var wielded = CompOrNull<WieldableComponent>(item.Value)?.Wielded == true;
        if (!wielded && (HasComp<MeleeRequiresWieldComponent>(item.Value)
                         || CompOrNull<CFWeaponComponent>(item.Value)?.Hands == CFWeaponHands.Two))
            return false;

        return CanTrip(user, target, waiveFreeHand: wielded);
    }

    /// <summary>A critical Trip rolls one die, even when the weapon has striking runes.</summary>
    public int SlamDownTripDie(EntityUid user)
    {
        if (_hands.TryGetActiveItem(user, out var item)
            && HasComp<CFMeleeWeaponComponent>(item.Value)
            && CompOrNull<WieldableComponent>(item.Value)?.Wielded == true
            && _weapons.TryStats(item.Value, out var stats))
            return Math.Max(6, stats.DamageDie);

        return 6;
    }

    /// <summary>Resolve the second attack after the Strike has already counted toward the penalty.</summary>
    public void SlamDown(EntityUid user, EntityUid target)
    {
        if (!_net.IsServer || !CanSlamDown(user, target))
            return;

        if (CompOrNull<CFCombatOptionsComponent>(user)?.CrashingSlam != true)
        {
            Trip(user, target, CFAttackMap.WithStrike);
            return;
        }

        _actions.CountAttack(user);
        ResolveTrip(user, target, CFDegree.CriticalSuccess, SlamDownTripDie(user));
    }

    /// <summary>One action: Athletics against the target's Reflex DC.</summary>
    public bool TryTrip(EntityUid user, EntityUid target)
    {
        if (!_net.IsServer || !CanTrip(user, target) || !_actions.TrySpendActions(user, 1))
            return false;

        return Trip(user, target, standalone: true);
    }

    // A stronger natural attack can be primary without taking away hair. An attack-replacing
    // stance or rage, however, must not inherit hair's hands-free maneuvers.
    private bool CanUseLivingHair(EntityUid user)
    {
        return _stances.Current(user)?.Attack == null
            && CompOrNull<CFCombatOptionsComponent>(user) is not { Raging: true, RageAttackDie: > 0 }
            && EntityManager.System<CFCharacterFeatureSystem>().HasLivingHair(user);
    }

    private int HairBonus(EntityUid user, out bool agile)
    {
        agile = true;
        return _activities.ManeuverPotency(user, _bonuses.Total(user, CFBonusStat.UnarmedPotency));
    }

    /// <summary>Prefer a held Trip weapon. Wolf jaws still require a free hand. Neither unarmed attack can be dropped.</summary>
    public int TripBonus(EntityUid user, EntityUid target, out EntityUid? used, out bool agile)
    {
        var bonus = _activities.ManeuverBonus(user, t => t.Trip, out used, out agile);
        if (used != null)
            return bonus;
        if (CanUseLivingHair(user))
            return HairBonus(user, out agile);
        if (_stances.Current(user)?.Attack?.TripWhileFlanking != true || _hands.CountFreeHands(user) == 0)
            return bonus;

        var unarmed = _strikes.UnarmedStats(user, target);
        if (!unarmed.Traits.Trip)
            return 0;

        agile = unarmed.Agile;
        var potency = Math.Max(unarmed.Potency, _bonuses.Total(user, CFBonusStat.UnarmedPotency));
        return _activities.ManeuverPotency(user, potency);
    }

    /// <summary>
    /// Resolves a Trip that is already paid for. A success knocks the target prone, a critical success also deals 1d6
    /// bludgeoning damage, and a critical failure puts the user on the ground.
    /// </summary>
    private bool Trip(EntityUid user, EntityUid target, CFAttackMap map = CFAttackMap.Count, bool standalone = false)
    {
        // A Trip inside another activity is not the previous action for Topple the Titans.
        var canTopple = standalone && _net.IsServer && _sizes.Size(target) > _sizes.Size(user) && !_conditions.IsProne(target);
        var bonus = TripBonus(user, target, out var used, out var agile);
        var degree = _conditions.RollSkill(user, target, "Athletics", CFAbility.Strength, CFDefenseType.Reflex,
            out var d20, out var total, attackTrait: true, bonus, map: map, agile: agile);
        if (map == CFAttackMap.Count && degree == CFDegree.CriticalFailure && TrySacrificeWeapon(user, used))
            degree = CFDegree.Failure;

        var success = ResolveTrip(user, target, degree);
        if (success && canTopple && !TerminatingOrDeleted(target) && _conditions.IsProne(target))
            RecordTopple(user, target, d20, total);
        return success;
    }

    private bool ResolveTrip(EntityUid user, EntityUid target, CFDegree degree, int die = 6)
    {
        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                _conditions.ReleaseGrab(target);
                _conditions.KnockProne(target);
                EntityManager.System<CFWoodlandMonsterSystem>().Flip(target);
                _effects.DealDamage(user, target, _effects.Roll(1, die, 0), "Bludgeoning", critical: false);
                _conditions.GainManeuverPanache(user);
                _popup.PopupEntity(Loc.GetString("cf-act-trip"), target);
                return true;
            case CFDegree.Success:
                _conditions.KnockProne(target);
                _conditions.GainManeuverPanache(user);
                _popup.PopupEntity(Loc.GetString("cf-act-trip"), target);
                return true;
            case CFDegree.CriticalFailure:
                _conditions.KnockProne(user);
                return false;
            default:
                _popup.PopupEntity(Loc.GetString("cf-act-trip-fail"), user, user);
                return false;
        }
    }

    #endregion

    #region Monster follow-ups

    /// <summary>
    /// Monster Core's Grab, Knockdown and Push: after a Strike that lists one lands, the monster Grapples, Trips or
    /// Shoves with that body part for 1 action, or none for the improved version. It needs no free hand. A Grab holds
    /// for 6 seconds, the monster's next turn, and a critical success restrains.
    /// </summary>
    public bool FollowUp(EntityUid user, EntityUid target, CFFollowUp kind, bool free)
    {
        if (!_net.IsServer || kind == CFFollowUp.None || !_mobState.IsAlive(target)
            || _conditions.Has(user, CFConditionKind.Restrained) || !_sizes.CanManeuver(user, target))
            return false;

        if (kind == CFFollowUp.Knockdown && _conditions.IsProne(target)
            || kind == CFFollowUp.Grab && CompOrNull<CFConditionComponent>(target)?.Grabbed == true)
        {
            return false;
        }

        if (!free && !_actions.TrySpendActions(user, 1))
            return false;

        switch (kind)
        {
            case CFFollowUp.Knockdown:
                return Trip(user, target, CFAttackMap.AfterStrike);
            case CFFollowUp.Push:
                Shove(user, target, CFAttackMap.AfterStrike);
                return true;
            default:
                var degree = _conditions.RollSkill(user, target, "Athletics", CFAbility.Strength, CFDefenseType.Fortitude, attackTrait: true, map: CFAttackMap.AfterStrike);
                if (!degree.IsSuccess())
                    return false;

                _conditions.ApplyGrabbed(target, user, 6f);
                if (degree == CFDegree.CriticalSuccess && CompOrNull<CFConditionComponent>(target)?.Grabbed == true)
                    _conditions.ApplyCondition(target, CFConditionKind.Restrained, 1, 6f, user, 0);

                return true;
        }
    }

    #endregion

    #region Jumps

    /// <summary>A jump costs 2 actions, or 1 with Quick Jump.</summary>
    public int JumpActions(EntityUid user)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.QuickJump == true ? 1 : 2;
    }

    private bool CanJump(EntityUid user)
    {
        return !_conditions.IsProne(user)
               && TryComp(user, out CFCombatantComponent? combat)
               && CFActivitySystem.LeapTiles(combat.SpeedFeet) > 0
               && _actions.CanAffordActions(user, JumpActions(user));
    }

    /// <summary>How far a plain Leap carries this creature, in feet.</summary>
    private int LeapFeet(EntityUid user) => _activities.LeapTiles(user) * 5;

    public int JumpDc(EntityUid user, int dc)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.AthleticMovement == true ? dc - 10 : dc;
    }

    /// <summary>
    /// Long Jump: Athletics, and the creature jumps the way it faces as far as the roll reaches, 5 feet for every 5
    /// rolled, up to its Speed. A roll that falls short is a plain Leap, and a critical failure ends prone.
    /// The rules have the jumper name a distance first and Stride 10 feet: here the roll sets the distance.
    /// </summary>
    public bool TryLongJump(EntityUid user)
    {
        if (!_net.IsServer || !CanJump(user) || !_actions.TrySpendActions(user, JumpActions(user)))
            return false;

        var leap = LeapFeet(user);
        var speed = Comp<CFCombatantComponent>(user).SpeedFeet;
        var dc = JumpDc(user, leap + 5);
        var degree = _conditions.RollSkillAgainst(user, "Athletics", CFAbility.Strength, dc, out var total,
            itemBonus: CompOrNull<CFKitsuneFoxComponent>(user)?.JumpBonus ?? 0, also: CFBonusStat.Jump);
        var feet = leap;
        if (degree.IsSuccess())
        {
            var most = speed + (CompOrNull<CFCombatOptionsComponent>(user)?.PowerfulLeap == true ? 5 : 0);
            var adjustment = leap + 5 - dc;
            feet = Math.Clamp((total + adjustment) / 5 * 5, leap, Math.Max(leap, most));
            if (CompOrNull<CFCombatOptionsComponent>(user) is { Raging: true, RagingAthlete: true })
                feet += 10;
        }

        _activities.LeapBy(user, feet / 5f);
        _popup.PopupEntity(Loc.GetString("cf-act-long-jump", ("feet", feet)), user, user);
        if (degree == CFDegree.CriticalFailure)
            _conditions.KnockProne(user);

        return degree.IsSuccess();
    }

    /// <summary>
    /// High Jump: Athletics against DC 30. A success clears 5 feet straight up and a critical success 8, landing a
    /// tile on. A failure is a plain Leap, and a critical failure only falls over.
    /// </summary>
    public bool TryHighJump(EntityUid user)
    {
        if (!_net.IsServer || !CanJump(user) || !_actions.TrySpendActions(user, JumpActions(user)))
            return false;

        var degree = _conditions.RollSkillAgainst(user, "Athletics", CFAbility.Strength, JumpDc(user, HighJumpDc), out _,
            itemBonus: CompOrNull<CFKitsuneFoxComponent>(user)?.JumpBonus ?? 0, also: CFBonusStat.Jump);
        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                _activities.LeapBy(user, 1f);
                _popup.PopupEntity(Loc.GetString("cf-act-high-jump", ("feet", 8)), user, user);
                return true;
            case CFDegree.Success:
                _activities.LeapBy(user, 1f);
                _popup.PopupEntity(Loc.GetString("cf-act-high-jump", ("feet", 5)), user, user);
                return true;
            case CFDegree.CriticalFailure:
                _conditions.KnockProne(user);
                return false;
            default:
                _activities.LeapBy(user, LeapFeet(user) / 5f);
                _popup.PopupEntity(Loc.GetString("cf-act-high-jump-fail"), user, user);
                return false;
        }
    }

    #endregion
}
