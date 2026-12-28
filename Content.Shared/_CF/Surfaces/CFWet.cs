using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// A soaked creature. It is only a look, except in a cold environment, whose damage it takes twice over. It lasts until
/// the creature sits by a burning fireplace for a while or is dried with Prestidigitation.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFWetComponent : Component
{
    /// <summary>Seconds spent beside a fire since it was last soaked. Server only.</summary>
    [DataField]
    public float Warmed;
}

/// <summary>Leaves the target wet: a spell or ability that drenches it.</summary>
public sealed partial class CFSoakEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFWetSystem>().Soak(target);
    }
}

public sealed partial class CFWetSystem : EntitySystem
{
    /// <summary>A few drops do not soak anyone.</summary>
    private const float LeastSplash = 5f;

    private static readonly ProtoId<ReagentPrototype> Water = "Water";

    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public void Soak(EntityUid uid)
    {
        if (!_net.IsServer || TerminatingOrDeleted(uid) || !HasComp<MobStateComponent>(uid))
            return;

        if (TryComp(uid, out CFWetComponent? wet))
        {
            wet.Warmed = 0f;
            return;
        }

        AddComp<CFWetComponent>(uid);
        _popup.PopupEntity(Loc.GetString("cf-wet-soaked"), uid, uid);
    }

    /// <summary>False when it was not wet.</summary>
    public bool Dry(EntityUid uid)
    {
        if (!_net.IsServer || !RemComp<CFWetComponent>(uid))
            return false;

        _popup.PopupEntity(Loc.GetString("cf-wet-dry"), uid, uid);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<CFWetComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-wet-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    /// <summary>Water thrown or poured over someone.</summary>
    [SubscribeLocalEvent]
    private void OnSplashed(Entity<CFCombatantComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch
            && args.Reagent.ID == Water.Id
            && args.ReagentQuantity.Quantity.Float() >= LeastSplash)
        {
            Soak(ent);
        }
    }
}
