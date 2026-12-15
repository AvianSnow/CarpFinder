using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Character;
using Content.Shared.CF.GOAP;

namespace Content.Server.CF.GOAP.Sensors;

/// <summary>
/// Whether a friend needs a spell this creature has: a dying ally it could bring back, one badly hurt, or friends who
/// would fight better blessed. Only for a creature with a spellbook, and judged by the same worth the turn plans with.
/// </summary>
public sealed partial class CFGOAPAllySensorSystem : EntitySystem
{
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;

    [SubscribeLocalEvent]
    private void OnSense(ref CFGOAPSenseEvent args)
    {
        if (HasComp<CFSpellbookComponent>(args.Creature) && _tactics.FriendsNeedAid(args.Creature))
            args.Facts |= CFGOAPFact.AllyInNeed;
    }
}
