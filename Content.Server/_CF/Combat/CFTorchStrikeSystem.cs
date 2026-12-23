using Content.Shared.Atmos.Components;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFTorchStrikeComponent : Component;

/// <summary>Only a lit torch adds fire to the wielder's melee hit.</summary>
public sealed partial class CFTorchStrikeSystem : EntitySystem
{
    [Dependency] private CFEffectSystem _effects = default!;

    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFTorchStrikeComponent> torch, ref CFStrikeResolvedEvent args)
    {
        if (!args.Melee || !args.Degree.IsSuccess() || CompOrNull<FlammableComponent>(torch)?.OnFire != true)
            return;

        var critical = args.Degree == CFDegree.CriticalSuccess;
        _effects.DealDamage(args.User, args.Target, critical ? 2 : 1, "Fire", critical, attackRoll: true);
    }
}
