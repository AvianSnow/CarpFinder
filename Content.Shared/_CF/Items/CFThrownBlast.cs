using Content.Shared.CF.Effects;
using Content.Shared.Throwing;
using Robust.Shared.Network;

namespace Content.Shared.CF.Items;

/// <summary>
/// A bead that goes off where it lands when it is thrown, as Frozen Lava does. What it does is the <c>CFAreaEffect</c>,
/// <c>CFCheck</c> and <c>CFDegreeEffects</c> beside this. Putting it down, or losing it, does nothing.
/// </summary>
[RegisterComponent]
public sealed partial class CFThrownBlastComponent : Component
{
    /// <summary>One action wakes the bead and one hurls it. <c>CFActionPoolSystem</c> takes them as it leaves the hand.</summary>
    public const int Actions = 2;

    [ViewVariables]
    public bool Spent;
}

public sealed partial class CFThrownBlastSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    [SubscribeLocalEvent]
    private void OnLand(Entity<CFThrownBlastComponent> bead, ref LandEvent args)
    {
        if (!_net.IsServer || bead.Comp.Spent || args.User is not { } user || TerminatingOrDeleted(user))
            return;

        bead.Comp.Spent = true;
        _effects.ResolveArea(bead, user, _transform.GetMapCoordinates(bead));

        // An Eternal Eruption goes back to its thrower. The server's CFSmallMagicSystem keeps the time.
        if (TryComp(bead, out CFReformsComponent? reforms))
            reforms.Thrower = user;
        else
            QueueDel(bead);
    }
}
