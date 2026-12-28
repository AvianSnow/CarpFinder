using Content.Shared.Body.Components;
using Content.Shared.CF.Combat;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// Creatures bleed on the floor: a little at a critical hit that cuts or stabs, more as they drop to 0 Hit Points. It is
/// the creature's own blood, and one with none leaves none. Nothing is taken from its stock bloodstream, whose
/// blood loss CarpFinder's Hit Points know nothing about.
/// </summary>
public sealed partial class CFSurfaceBloodSystem : EntitySystem
{
    private const int CutUnits = 5;
    private const int DropUnits = 15;

    /// <summary>A tile that is this full takes no more, or a long fight in a doorway would flood the room.</summary>
    private const int FullUnits = 30;

    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;
    [Dependency] private CFSurfaceLiquidSystem _liquids = default!;

    [SubscribeLocalEvent]
    private void OnDamaged(Entity<BloodstreamComponent> ent, ref CFDamagedEvent args)
    {
        if (!_net.IsServer || TerminatingOrDeleted(ent))
            return;

        var dropped = TryComp(ent, out CFCombatantComponent? combat) && combat.CurrentHp <= 0;
        var cut = args.CriticalHit && (args.DamageType is "Slashing" or "Piercing");
        if (dropped || cut)
            Bleed(ent, dropped ? DropUnits : CutUnits);
    }

    private void Bleed(Entity<BloodstreamComponent> ent, int units)
    {
        var blood = new Solution(ent.Comp.BloodReferenceSolution);
        if (blood.Volume <= FixedPoint2.Zero || Full(ent, blood.Contents[0].Reagent.Prototype))
            return;

        blood.ScaleTo(FixedPoint2.New(units));
        _puddles.TrySpillAt(ent.Owner, blood, out _, sound: false);
    }

    private bool Full(EntityUid uid, string blood)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return true;

        var anchored = _maps.GetAnchoredEntities(gridUid, grid, _maps.TileIndicesFor(gridUid, grid, xform.Coordinates));
        while (anchored.MoveNext(out var puddle))
        {
            if (HasComp<PuddleComponent>(puddle) && _liquids.Amount(puddle.Value, blood) >= FullUnits)
                return true;
        }

        return false;
    }
}
