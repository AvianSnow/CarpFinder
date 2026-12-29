using Content.Shared.CF.Actions;
using Content.Shared.CF.Surfaces;
using Content.Shared.Interaction.Events;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// A flask that lets out gas where it breaks, beside a <see cref="CFShatterComponent"/>: a smoke ball. Used in hand, it is
/// broken at the user's feet for 1 action.
/// </summary>
[RegisterComponent]
public sealed partial class CFGasFlaskComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CFSurfaceGasPrototype> Gas;

    /// <summary>The burst's radius.</summary>
    [DataField]
    public int Feet = 5;
}

public sealed partial class CFGasFlaskSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFShatterSystem _shatter = default!;
    [Dependency] private CFSurfaceReactionSystem _surfaces = default!;

    [SubscribeLocalEvent]
    private void OnShattered(Entity<CFGasFlaskComponent> flask, ref CFShatteredEvent args)
    {
        _surfaces.ReleaseAround(args.Coordinates, flask.Comp.Gas, flask.Comp.Feet);
    }

    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<CFGasFlaskComponent> flask, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp(flask, out CFShatterComponent? shatter))
            return;

        args.Handled = true;
        if (_net.IsServer && !shatter.Broken && _pool.TrySpendActions(args.User, 1))
            _shatter.Shatter((flask, shatter), args.User);
    }
}

/// <summary>Lets a gas out around the user, as a Cloud Pouch does.</summary>
public sealed partial class CFReleaseGasEffect : Content.Shared.CF.Effects.CFEffect
{
    [DataField(required: true)]
    public ProtoId<CFSurfaceGasPrototype> Gas;

    [DataField]
    public int Feet = 5;

    public override void Apply(IEntityManager entities, Content.Shared.CF.Effects.CFEffectArgs args)
    {
        entities.System<CFSurfaceReactionSystem>()
            .ReleaseAround(entities.GetComponent<TransformComponent>(args.User).Coordinates, Gas, Feet);
    }
}

/// <summary>Coats the weapon the action belongs to with a poison for its next hit (the Serpent Dagger's own venom).</summary>
public sealed partial class CFCoatOwnWeaponEffect : Content.Shared.CF.Effects.CFEffect
{
    [DataField(required: true)]
    public ProtoId<Content.Shared.CF.Afflictions.CFAfflictionPrototype> Affliction;

    public override void Apply(IEntityManager entities, Content.Shared.CF.Effects.CFEffectArgs args)
    {
        // The action is kept in a container of the weapon.
        var weapon = entities.GetComponent<TransformComponent>(args.Source).ParentUid;
        if (!entities.HasComponent<Content.Shared.CF.Combat.CFWeaponComponent>(weapon))
            return;

        entities.EnsureComponent<Content.Shared.CF.Afflictions.CFWeaponCoatingComponent>(weapon).Affliction = Affliction;
    }
}
