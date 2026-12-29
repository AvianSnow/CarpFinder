using Content.Shared.CF.Actions;
using Content.Shared.CF.Traits;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>
/// A weapon whose shaft lengthens (Fighter's Fork). Use in hand spends 1 action: long, it takes both hands and has the
/// traits in <see cref="LongTraits"/>; short, it is held in one hand and has those in <see cref="ShortTraits"/>. A long one
/// that has slipped out of the second hand is only gripped again, for free.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFReachModeComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Long;

    [DataField]
    public List<ProtoId<CFTraitPrototype>> ShortTraits = new();

    [DataField]
    public List<ProtoId<CFTraitPrototype>> LongTraits = new();

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/change_jaws.ogg");

    /// <summary>The stock swing range of the short weapon.</summary>
    [ViewVariables]
    public float? ShortRange;
}

public sealed partial class CFReachModeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedWieldableSystem _wield = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFFlankingSystem _flanking = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;

    [SubscribeLocalEvent(before: [typeof(SharedWieldableSystem)])]
    private void OnUseInHand(Entity<CFReachModeComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_net.IsServer)
            Use(ent, args.User);
    }

    public bool Use(Entity<CFReachModeComponent> ent, EntityUid user)
    {
        var wielded = CompOrNull<WieldableComponent>(ent)?.Wielded == true;
        if (ent.Comp.Long && !wielded)
            return _wield.TryWield(ent.Owner, user);

        // Nothing is spent when the other hand has no room for it.
        if (!ent.Comp.Long && !wielded && !_wield.CanWield(ent.Owner, user) || !_actions.TrySpendActions(user, 1))
            return false;

        SetLong(ent, !ent.Comp.Long);
        if (ent.Comp.Long && !wielded)
            _wield.TryWield(ent.Owner, user);
        else if (!ent.Comp.Long)
            _wield.TryUnwield(ent.Owner, user);

        _flanking.RefreshReach(user);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Long ? "cf-reach-mode-long" : "cf-reach-mode-short", ("weapon", ent.Owner)), user, user);
        return true;
    }

    private void SetLong(Entity<CFReachModeComponent> ent, bool extended)
    {
        ent.Comp.Long = extended;
        Dirty(ent);

        var traits = EnsureComp<CFTraitComponent>(ent);
        traits.Traits.ExceptWith(extended ? ent.Comp.ShortTraits : ent.Comp.LongTraits);
        traits.Traits.UnionWith(extended ? ent.Comp.LongTraits : ent.Comp.ShortTraits);
        Dirty(ent, traits);

        if (TryComp(ent, out CFWeaponComponent? weapon))
        {
            weapon.Hands = extended ? CFWeaponHands.Two : CFWeaponHands.One;
            Dirty(ent, weapon);
        }

        if (extended)
            EnsureComp<MeleeRequiresWieldComponent>(ent);
        else
            RemComp<MeleeRequiresWieldComponent>(ent);

        if (!TryComp(ent, out MeleeWeaponComponent? melee))
            return;

        ent.Comp.ShortRange ??= melee.Range;
        melee.Range = extended
            ? Math.Max(ent.Comp.ShortRange.Value, CFFlanking.Ss14SwingRange(_weapons.ReachFeet(ent)))
            : ent.Comp.ShortRange.Value;
        Dirty(ent, melee);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFReachModeComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Long ? "cf-reach-mode-examine-long" : "cf-reach-mode-examine-short"));
    }
}
