using Content.Server.Ghost;
using Content.Shared.CCVar;
using Content.Shared.CF.Combat;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;

namespace Content.Server.CF.Combat;

/// <summary>
/// Succumb, last words and the ghost command kill a critical body. Stock does it with suffocation damage, which
/// <see cref="CFStockDamageSystem"/> cancels, so the body stayed critical. This kills it by our own rules first.
/// </summary>
public sealed partial class CFSuccumbSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFDyingSystem _dying = default!;

    [SubscribeLocalEvent]
    private void OnGhost(GhostAttemptHandleEvent args)
    {
        if (args.Handled
            || !args.CanReturnGlobal
            || !_config.GetCVar(CCVars.GhostKillCrit)
            || args.Mind.CurrentEntity is not { } body
            || !HasComp<CFCombatantComponent>(body)
            || !_mobState.IsCritical(body))
        {
            return;
        }

        _dying.Kill(body);

        // A worn Resurrection Gem or the like saved it, so the player stays in the body.
        if (!_mobState.IsDead(body))
            args.Handled = true;
    }
}
