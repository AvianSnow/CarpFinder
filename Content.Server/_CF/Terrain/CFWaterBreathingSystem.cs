using Content.Server.Body.Systems;
using Content.Shared.Atmos;
using Content.Shared.CF.Terrain;
using Robust.Shared.Timing;

namespace Content.Server.CF.Terrain;

/// <summary>Once held air is gone, leave asphyxiation and recovery to the body's normal breathing system.</summary>
public sealed partial class CFWaterBreathingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent(after: [typeof(InternalsSystem)])]
    private void OnInhale(Entity<CFTerrainWalkerComponent> ent, ref InhaleLocationEvent args)
    {
        if (ent.Comp.Water != CFWaterState.Submerged || ent.Comp.WaterBreathing || args.Gas != null
            || _timing.CurTime < ent.Comp.AirUntil)
            return;

        args.Gas = new GasMixture(Atmospherics.CellVolume);
    }
}
