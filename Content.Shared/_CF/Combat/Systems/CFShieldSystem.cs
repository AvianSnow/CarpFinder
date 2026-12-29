using Content.Shared.CF.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Raise a Shield's AC bonus and Shield Block, with shield hit points, broken, and destroyed.
/// </summary>
public sealed partial class CFShieldSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private Content.Shared.Movement.Systems.MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFEmblazonSystem _emblazon = default!;
    [Dependency] private CFAuraSystem _auras = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    private bool IsImplement(EntityUid user, EntityUid item)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.ShieldImplement == true
            && CompOrNull<CFImplementComponent>(item)?.Kind == CFImplementKind.Shield;
    }

    private bool CanRaise(EntityUid user, Entity<CFShieldComponent> shield)
    {
        return !shield.Comp.Broken || IsImplement(user, shield.Owner);
    }

    public void ChangeHitPoints(EntityUid user, Entity<CFShieldComponent> shield, int change)
    {
        shield.Comp.Hp = Math.Clamp(shield.Comp.CurrentHp + change, 0, shield.Comp.MaxHp);
        if (shield.Comp.Hp == 0 && IsImplement(user, shield.Owner))
        {
            shield.Comp.Hp = 1;
            shield.Comp.SavedFromDestruction = true;
        }

        if (!shield.Comp.Broken)
            shield.Comp.SavedFromDestruction = false;

        Dirty(shield);
    }

    public void RaiseImplement(EntityUid user)
    {
        if (CompOrNull<CFCombatantComponent>(user)?.Level is not >= 5)
            return;

        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (IsImplement(user, item) && TryComp(item, out CFShieldComponent? shield))
            {
                SetRaised((item, shield), true);
                return;
            }
        }
    }

    public bool TryGetRaisedAdeptShield(EntityUid user, out Entity<CFShieldComponent> shield)
    {
        shield = default;
        return CompOrNull<CFCombatOptionsComponent>(user)?.AdeptImplement == CFImplementKind.Shield
            && TryGetRaisedShield(user, out shield) && IsImplement(user, shield.Owner);
    }

    /// <summary>
    /// The raised shield that can Shield Block this damage although no Strike dealt it: an adept's warding shield when it is
    /// magical, a Spellguard Shield when it is from a spell aimed at the holder.
    /// </summary>
    public bool TryGetSpellBlocker(EntityUid user, bool magical, bool aimedSpell, out Entity<CFShieldComponent> shield)
    {
        if (magical && TryGetRaisedAdeptShield(user, out shield))
            return true;

        return TryGetRaisedShield(user, out shield) && aimedSpell && shield.Comp.GuardsSpells;
    }

    /// <summary>A shield in either hand that can be raised, including a broken warding shield.</summary>
    public bool TryGetUsableShield(EntityUid user, out Entity<CFShieldComponent> shield)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!TryComp(held, out CFShieldComponent? comp) || !CanRaise(user, (held, comp)))
                continue;

            shield = (held, comp);
            return true;
        }

        shield = default;
        return false;
    }

    /// <summary>The raised shield in either hand, if any. The one check for "is their shield up".</summary>
    public bool TryGetRaisedShield(EntityUid user, out Entity<CFShieldComponent> shield)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!TryComp(held, out CFShieldComponent? comp) || !comp.Raised || !CanRaise(user, (held, comp)))
                continue;

            shield = (held, comp);
            return true;
        }

        shield = default;
        return false;
    }

    public void SetRaised(Entity<CFShieldComponent> shield, bool raised)
    {
        if (shield.Comp.Raised == raised)
            return;

        shield.Comp.Raised = raised;
        if (!raised)
            shield.Comp.CoverPosition = null;

        RefreshAura(shield);
        Dirty(shield);
    }

    /// <summary>What a raised shield adds to its holder's aura starts and ends with it.</summary>
    private void RefreshAura(Entity<CFShieldComponent> shield)
    {
        if (!_net.IsServer || shield.Comp.WhileRaised.Count == 0)
            return;

        var source = $"shield:{shield.Owner}";
        if (shield.Comp.AuraHolder is { } old)
        {
            shield.Comp.AuraHolder = null;
            if (!TerminatingOrDeleted(old))
                _auras.Remove(old, source);
        }

        if (!shield.Comp.Raised || Transform(shield).ParentUid is not { Valid: true } holder || !_hands.IsHolding(holder, shield))
            return;

        shield.Comp.AuraHolder = holder;
        _auras.Add(holder, shield.Comp.WhileRaised, source: source);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFShieldComponent> ent, ref ComponentShutdown args)
    {
        SetRaised(ent, false);
    }

    /// <summary>The circumstance bonus to AC the raised shield gives right now.</summary>
    public int RaisedBonus(EntityUid user)
    {
        if (!TryGetRaisedShield(user, out var shield))
            return 0;

        if (InCover(user, shield))
            return shield.Comp.TakeCoverBonus;

        // Elegant Buckler: only a buckler gives as little as +1.
        var bonus = shield.Comp.AcBonus == 1 && CompOrNull<CFCombatOptionsComponent>(user)?.ElegantBuckler == true ? 2 : shield.Comp.AcBonus;
        return shield.Comp.SavedFromDestruction ? Math.Max(0, bonus - 1) : bonus;
    }

    private bool InCover(EntityUid user, Entity<CFShieldComponent> shield)
    {
        return shield.Comp.CoverPosition is { } spot
               && spot.TryDistance(EntityManager, Transform(user).Coordinates, out var distance)
               && distance < 0.5f;
    }

    /// <summary>Any attack roll ends Take Cover.</summary>
    public void EndCover(EntityUid user)
    {
        if (TryGetRaisedShield(user, out var shield) && shield.Comp.CoverPosition != null)
        {
            shield.Comp.CoverPosition = null;
            Dirty(shield);
        }
    }

    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<CFShieldComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Raised)
        {
            SetRaised(ent, false);
            _popup.PopupEntity(Loc.GetString("cf-act-shield-lowered"), args.User, args.User);
            return;
        }

        if (!CanRaise(args.User, ent) || !_actions.TrySpendActions(args.User, 1))
            return;

        SetRaised(ent, true);
        _popup.PopupEntity(Loc.GetString("cf-act-shield-raised"), args.User, args.User);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFShieldComponent> ent, ref GotUnequippedHandEvent args)
    {
        SetRaised(ent, false);
        _speed.RefreshMovementSpeedModifiers(args.User);
    }

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFShieldComponent> ent, ref GotEquippedHandEvent args)
    {
        _speed.RefreshMovementSpeedModifiers(args.User);
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFShieldComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (ent.Comp.TakeCoverBonus <= 0 || !ent.Comp.Raised || ent.Comp.CoverPosition != null || !_hands.IsHolding(args.User, ent.Owner))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-shield-take-cover"),
            Act = () => TakeCover(ent, user),
        });
    }

    public bool TakeCover(Entity<CFShieldComponent> shield, EntityUid user)
    {
        if (!shield.Comp.Raised || !_actions.TrySpendActions(user, 1))
            return false;

        shield.Comp.CoverPosition = Transform(user).Coordinates;
        Dirty(shield);
        return true;
    }

    /// <summary>
    /// Shield Block: the damage is reduced by the shield's Hardness, then both the shield and the creature
    /// take what is left. Returns the damage that still reaches the creature.
    /// </summary>
    /// <param name="attacker">Who dealt it, for a shield that answers (<see cref="CFShieldComponent.OnBlock"/>).</param>
    public int Block(EntityUid user, Entity<CFShieldComponent> shield, int damage, EntityUid? attacker = null)
    {
        if (damage <= 0)
            return 0;
        if (shield.Comp.Broken)
            return damage;

        // Blessed Shield is a minor reinforcing rune: 3 more Hardness, to 8 at most.
        var blessed = CompOrNull<CFCombatOptionsComponent>(user)?.BlessedShield == true
            ? Math.Clamp(8 - shield.Comp.Hardness, 0, 3)
            : 0;
        var blocked = Math.Min(damage, shield.Comp.Hardness + blessed + _emblazon.Bonus(user, shield));
        var through = damage - blocked;
        if (blocked > 0)
            _popup.PopupEntity(Loc.GetString("cf-act-shield-block", ("amount", blocked)), user);

        if (through <= 0)
            return 0;

        // The spines of a Spined Shield take what they can before the shield does.
        var broken = through;
        if (TryComp(shield, out CFSpinesComponent? spines))
            broken = EntityManager.System<CFSpinesSystem>().Absorb((shield, spines), user, broken);

        if (broken > 0)
            DamageShield(user, shield, broken);

        if (_net.IsServer && shield.Comp.OnBlock.Count > 0 && attacker is { } foe && foe != user && _effects.Adjacent(user, foe))
        {
            _effects.Run(shield.Comp.OnBlock, new CFEffectArgs
            {
                User = user,
                Source = shield,
                Target = foe,
                Position = Transform(foe).Coordinates,
                Degree = CFDegree.Success,
                Defense = CFDefenseType.None,
            });
            _popup.PopupEntity(Loc.GetString("cf-shield-answers", ("shield", shield.Owner)), user);
        }

        return through;
    }

    public void DamageShield(EntityUid user, Entity<CFShieldComponent> shield, int amount)
    {
        var wasBroken = shield.Comp.Broken;
        ChangeHitPoints(user, shield, -amount);

        if (shield.Comp.Hp <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-shield-destroyed", ("shield", shield.Owner)), user);
            if (_net.IsServer)
                QueueDel(shield);
            return;
        }

        if (!wasBroken && shield.Comp.Broken)
        {
            if (!IsImplement(user, shield.Owner))
                SetRaised(shield, false);
            _popup.PopupEntity(Loc.GetString("cf-shield-broken", ("shield", shield.Owner)), user);
        }
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<CFShieldComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(CFShieldSystem), 2))
        {
            args.PushMarkup(Loc.GetString(
                !ent.Comp.Broken ? "cf-shield-examine"
                    : IsImplement(args.Examiner, ent.Owner) ? "cf-shield-examine-warding" : "cf-shield-examine-broken",
                ("hp", ent.Comp.CurrentHp),
                ("max", ent.Comp.MaxHp),
                ("bt", ent.Comp.BrokenThreshold),
                ("hardness", ent.Comp.Hardness),
                ("ac", ent.Comp.SavedFromDestruction ? Math.Max(0, ent.Comp.AcBonus - 1) : ent.Comp.AcBonus)));

            // A shield has no proficiency of its own: what tells a creature apart with one is Shield Block.
            if (HasComp<CFCombatantComponent>(args.Examiner))
            {
                var known = CompOrNull<CFCombatOptionsComponent>(args.Examiner)?.ShieldBlock == true;
                args.PushMarkup(Loc.GetString("cf-shield-examine-block", ("known", known ? "true" : "false")));
            }
        }
    }
}
