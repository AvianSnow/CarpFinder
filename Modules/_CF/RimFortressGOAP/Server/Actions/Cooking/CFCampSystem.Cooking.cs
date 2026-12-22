using Content.Server.CF.GOAP.Society;
using Robust.Shared.Map;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    // Use the same selection as KeepNest so an order, tool shortage or another cook's claim
    // cannot turn into a second reservation. The real step fetches, heats and plates the food.
    private bool HasKitchenWork(Entity<CFGOAPComponent> cook, CFGOAPSocialComponent social,
        Entity<CFGOAPTribeComponent> tribe, MapCoordinates here)
    {
        if (!_tribes.Does(tribe, cook, CFTribeJob.Cook))
            return false;

        // A plate on its way from the pantry to the pan looks like a loose valuable.
        // Keep the accepted errand until the step releases it, or the cook will put the plate back.
        if (cook.Comp.Goal?.Id == Cook && social.Errand is { } current && !TerminatingOrDeleted(current))
            return true;

        return _society.TryFindChore(cook, tribe.Comp, here, out var station, out var chore)
            && chore is CFChoreKind.FeedFire or CFChoreKind.LoadCooker or CFChoreKind.FillCooker
                or CFChoreKind.HeatCooker or CFChoreKind.ServeDish
            && !TerminatingOrDeleted(station)
            && Transform(station).MapID == here.MapId;
    }
}
