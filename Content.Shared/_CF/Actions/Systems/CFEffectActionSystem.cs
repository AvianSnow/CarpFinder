using Content.Shared.Actions.Events;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Network;

namespace Content.Shared.CF.Actions;

/// <summary>Runs actions that only apply effects. See <see cref="CFEffectActionComponent"/>.</summary>
public sealed partial class CFEffectActionSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFInventorSystem _inventor = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFSpinesSystem _spines = default!;
    [Dependency] private Content.Shared.Throwing.ThrowingSystem _throwing = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private Content.Shared.CF.Factions.CFFactionSystem _factions = default!;
    [Dependency] private Content.Shared.CF.Classes.CFThrallSystem _thralls = default!;

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFEffectActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (ent.Comp.NeedsNoFocus
            && TryComp(args.User, out Content.Shared.CF.Spells.CFFocusPoolComponent? book)
            && book.FocusSpent < book.FocusPoints)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-no-focus");
            return;
        }

        if (ent.Comp.NeedsRaisedShield && !_shields.TryGetRaisedShield(args.User, out _))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-raised-shield");
            return;
        }

        if (ent.Comp.SpendsSpine && !_spines.TryGet(args.User, out _))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-spines-none");
            return;
        }

        if (ent.Comp.NeedsThrallFeet > 0 && _thralls.Nearest(args.User, _transform.GetMapCoordinates(args.User), ent.Comp.NeedsThrallFeet) == null)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-thrall");
            return;
        }

        if (ent.Comp.NeedsMediumOrHeavyArmor
            && !(_armor.TryGetWornArmor(args.User, out var armor)
                 && armor.Comp.Category is CFArmorCategory.Medium or CFArmorCategory.Heavy))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-armor");
            return;
        }

        if (ent.Comp.NeedsLightLoad
            && (_armor.TryGetWornArmor(args.User, out var worn) && worn.Comp.Category == CFArmorCategory.Heavy
                || CompOrNull<Content.Shared.CF.Items.CFEncumbranceComponent>(args.User)?.Encumbered == true))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-light-load");
            return;
        }

        if (ent.Comp.NeedsBloodMagic && !EntityManager.System<Content.Shared.CF.Classes.CFBloodMagicSystem>().Recent(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-blood-magic");
            return;
        }

        var curses = EntityManager.System<Content.Shared.CF.Classes.CFCurseboundSystem>();
        if (ent.Comp.Cursebound && !curses.CanRaise(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-oracle-cursebound-max");
            return;
        }

        if (ent.Comp.NeedsDamagingSpell && !curses.DamagingSpellRecent(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-oracle-needs-spell");
            return;
        }

        if (ent.Comp.NeedsRaging && CompOrNull<Content.Shared.CF.Combat.CFCombatOptionsComponent>(args.User)?.Raging != true)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-strike-action-needs-rage");
            return;
        }

        if (ent.Comp.NeedsDeadEnemy
            && (args.Target is not { } corpse || !_mobState.IsDead(corpse) || !_factions.CanHarm(args.User, corpse)))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-dead-enemy");
            return;
        }

        if (ent.Comp.NeedsTwoHanded != CFTwoHandedNeed.No && !HoldsTwoHanded(args.User, ent.Comp.NeedsTwoHanded))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-strike-action-needs-two-handed");
            return;
        }

        if (ent.Comp.NeedsWeaponAndFreeHand && !HoldsOneWeaponOnly(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-strike-action-needs-free-hand");
            return;
        }

        if (ent.Comp.Unstable && !_inventor.CanUseUnstable(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-inventor-unstable-cannot");
            return;
        }

        if (MissingFreeHand(ent, args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-free-hand");
            return;
        }

        if (ent.Comp.NeedsGrabbedFoe && EntityManager.System<CFConditionSystem>().Grabbing(args.User) == null)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-grabbed");
            return;
        }

        if (ent.Comp.NeedsBothHandsFree && _hands.CountFreeHands(args.User) < 2)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-act-needs-both-hands");
            return;
        }

        if (!ent.Comp.NeedsWeaponInEachHand || TwinParryBonus(args.User) != 0)
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-act-needs-two-weapons");
    }

    /// <summary>Rushes the user toward the target, up to this many feet, stopping one tile short, as a Strike action closes.</summary>
    private void Rush(EntityUid mover, EntityUid target, int feet)
    {
        var from = _transform.GetWorldPosition(mover);
        var gap = _transform.GetWorldPosition(target) - from;
        var distance = gap.Length();
        if (distance < 0.01f)
            return;

        var tiles = Math.Min(feet / CFMelee.FeetPerTile, distance - 1f);
        if (tiles <= 0.1f)
            return;

        _throwing.TryThrow(mover, Transform(mover).Coordinates.Offset(gap / distance * tiles), RushSpeed, doSpin: false);
    }

    private const float RushSpeed = 10f;

    private bool HoldsTwoHanded(EntityUid user, CFTwoHandedNeed need)
    {
        if (EntityManager.System<CFStanceSystem>().InHaftStance(user))
            return false;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (CompOrNull<CFWeaponComponent>(held)?.Hands != CFWeaponHands.Two)
                continue;

            if (need == CFTwoHandedNeed.Ranged ? HasComp<CFRangedWeaponComponent>(held) : HasComp<CFMeleeWeaponComponent>(held))
                return true;
        }

        return false;
    }

    private bool HoldsOneWeaponOnly(EntityUid user)
    {
        if (_hands.CountFreeHands(user) == 0)
            return false;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<CFMeleeWeaponComponent>(held) && CompOrNull<CFWeaponComponent>(held)?.Hands != CFWeaponHands.Two)
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnInstant(Entity<CFEffectActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled || ent.Comp.NeedsWeaponInEachHand && TwinParryBonus(args.Performer) == 0
            || ent.Comp.NeedsTwoHanded != CFTwoHandedNeed.No
            && EntityManager.System<CFStanceSystem>().InHaftStance(args.Performer))
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        _vfx.Use(args.Performer, ent);
        if (ent.Comp.RaisesShield && _shields.TryGetUsableShield(args.Performer, out var shield))
            _shields.SetRaised(shield, true);

        // An action with an area around its user reaches everyone in it (Oracular Warning).
        if (HasComp<CFAreaEffectComponent>(ent))
            _effects.ResolveArea(ent, args.Performer, _transform.GetMapCoordinates(args.Performer));
        else if (ent.Comp.NeedsGrabbedFoe)
        {
            if (EntityManager.System<CFConditionSystem>().Grabbing(args.Performer) is { } grabbed)
                _effects.ResolveTarget(ent, args.Performer, grabbed);
        }
        else
            _effects.ResolveTarget(ent, args.Performer, args.Performer);

        if (ent.Comp.Cursebound)
            EntityManager.System<Content.Shared.CF.Classes.CFCurseboundSystem>().Raise(args.Performer);

        if (ent.Comp.Unstable)
            _inventor.RollUnstable(args.Performer);
    }

    private bool MissingFreeHand(Entity<CFEffectActionComponent> ent, EntityUid user)
    {
        if (!ent.Comp.NeedsFreeHand || _hands.CountFreeHands(user) > 0)
            return false;

        return CompOrNull<CFDegreeEffectsComponent>(ent)?.Effects is not [CFDirtyTrickEffect]
               || EntityManager.System<CFManeuverSystem>().DirtyTrickWeapon(user) == null;
    }

    [SubscribeLocalEvent]
    private void OnTarget(Entity<CFEffectActionComponent> ent, ref CFActivityTargetEvent args)
    {
        if (args.Handled || MissingFreeHand(ent, args.Performer))
            return;

        // A target the action's CFTargeting rules out: a creature without the trait it asks for (Vow of Mortal Defiance),
        // or a friend. It is left unhandled, so it costs nothing. An action that needs a dead enemy has checked its own
        // target already, and the filter turns every dead creature away.
        if (_net.IsServer && !ent.Comp.NeedsDeadEnemy && !_effects.CanTarget(ent, args.Performer, args.Target))
        {
            EntityManager.System<Content.Shared.Popups.SharedPopupSystem>().PopupEntity(Loc.GetString("cf-act-cannot-target"), args.Performer, args.Performer);
            return;
        }

        if (_net.IsServer && ent.Comp.SpendsSpine && !_effects.InRange(ent, args.Performer, args.Target))
        {
            EntityManager.System<Content.Shared.Popups.SharedPopupSystem>().PopupEntity(Loc.GetString("cf-spell-out-of-range"), args.Performer, args.Performer);
            return;
        }

        if (_net.IsServer && ent.Comp.WhispersOfWeakness
            && !EntityManager.System<CFManeuverSystem>().Whisper(args.Performer, args.Target))
        {
            EntityManager.System<Content.Shared.Popups.SharedPopupSystem>().PopupEntity(Loc.GetString("cf-whispers-repeat"), args.Performer, args.Performer);
            return;
        }

        args.Handled = true;
        if (!_net.IsServer)
            return;

        _vfx.Use(args.Performer, ent);
        if (ent.Comp.RaisesShield && _shields.TryGetUsableShield(args.Performer, out var shield))
            _shields.SetRaised(shield, true);

        if (ent.Comp.ClosesFeet > 0)
            Rush(args.Performer, args.Target, ent.Comp.ClosesFeet);

        _vfx.Beam(ent, args.Performer, args.Target);
        if (ent.Comp.SpendsSpine)
        {
            // The spine flies, and rolls when it gets there.
            if (_spines.TryGet(args.Performer, out var spined))
            {
                _spines.Break(spined, 1);
                _effects.DeliverToTarget(ent, args.Performer, args.Target);
            }
        }
        else if (!ent.Comp.WhispersOfWeakness)
            _effects.ResolveTarget(ent, args.Performer, args.Target);
        if (ent.Comp.Cursebound)
            EntityManager.System<Content.Shared.CF.Classes.CFCurseboundSystem>().Raise(args.Performer);

        if (ent.Comp.Unstable)
            _inventor.RollUnstable(args.Performer);
    }
}
