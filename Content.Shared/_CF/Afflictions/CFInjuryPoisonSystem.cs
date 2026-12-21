using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Afflictions;

[RegisterComponent]
public sealed partial class CFInjuryPoisonComponent : Component
{
    [DataField(required: true)] public ProtoId<CFAfflictionPrototype> Affliction;
}

/// <summary>One coating belongs to the weapon, even if the wielder changes.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFWeaponCoatingComponent : Component
{
    public ProtoId<CFAfflictionPrototype> Affliction;
    public EntityUid? SimpleSource;
    public bool Toxicologist;
    public int InfusedDc;
    public int VialDice;
    public TimeSpan Expires;
}

public sealed partial class CFInjuryPoisonSystem : EntitySystem
{
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFAfflictionSystem _afflictions = default!;
    [Dependency] private INetManager _net = default!;

    [SubscribeLocalEvent]
    private void OnUse(Entity<CFInjuryPoisonComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        foreach (var held in _hands.EnumerateHeld(args.User))
        {
            if (held != ent.Owner && ValidWeapon(held))
            {
                Apply(args.User, ent, held);
                return;
            }
        }

        _popup.PopupEntity(Loc.GetString("cf-poison-need-weapon"), args.User, args.User);
    }

    private bool ValidWeapon(EntityUid uid)
    {
        return TryComp(uid, out CFWeaponComponent? weapon)
            && (CompOrNull<CFDamageModeComponent>(uid)?.Current?.Id ?? weapon.DamageType.Id) is "Piercing" or "Slashing";
    }

    public bool Apply(EntityUid user, Entity<CFInjuryPoisonComponent> dose, EntityUid weapon)
    {
        var swift = EntityManager.System<Content.Shared.CF.Character.CFCharacterFeatureSystem>().HasFeat(user, "CFPoisonWeapon");
        swift |= CompOrNull<CFCombatOptionsComponent>(user)?.ToxicologistField == true;
        return Coat(user, dose, weapon, swift ? 1 : 2);
    }

    private bool Coat(EntityUid user, Entity<CFInjuryPoisonComponent> dose, EntityUid weapon, int cost)
    {
        if (!_net.IsServer || TerminatingOrDeleted(dose.Owner) || EntityManager.IsQueuedForDeletion(dose.Owner)
            || !_hands.IsHolding(user, dose.Owner) || !_hands.IsHolding(user, weapon) || !ValidWeapon(weapon))
            return false;

        if (HasComp<CFWeaponCoatingComponent>(weapon))
        {
            _popup.PopupEntity(Loc.GetString("cf-poison-already"), user, user);
            return false;
        }

        if (cost > 0 && !_actions.TrySpendActions(user, cost))
            return false;

        EnsureComp<CFWeaponCoatingComponent>(weapon).Affliction = dose.Comp.Affliction;
        QueueDel(dose.Owner);
        _popup.PopupEntity(Loc.GetString("cf-poison-coated"), user, user);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<CFWeaponCoatingComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-poison-examine"));
    }

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFWeaponCoatingComponent> ent, ref CFStrikeResolvedEvent args)
    {
        if (!_net.IsServer || args.Degree == CFDegree.Failure)
            return;

        var coating = ent.Comp;
        var poison = coating.Affliction;
        var simple = coating.SimpleSource != null;
        RemComp<CFWeaponCoatingComponent>(ent.Owner);
        if (!args.Degree.IsSuccess() || args.Damage <= 0 || args.DamageType is not ("Piercing" or "Slashing")
            || !HasComp<CFCombatantComponent>(args.Target))
            return;

        if (coating.Expires != TimeSpan.Zero && coating.Expires <= _timing.CurTime)
            return;
        var acid = coating.Toxicologist && UseAcid(args.Target);
        if (coating.VialDice > 0)
        {
            var amount = 0;
            for (var i = 0; i < coating.VialDice; i++)
                amount += _random.Next(1, 7);
            _effects.DealDamage(args.User, args.Target, amount, acid ? "Acid" : "Poison", false);
        }
        else if (simple)
            _effects.DealDamage(args.User, args.Target, _random.Next(1, 5), "Poison", false);
        else
            _afflictions.Expose(args.Target, poison, coating.InfusedDc, acid);
    }
}
