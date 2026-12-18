using Content.Server.CF.Farming;
using Content.Shared.CF.Farming;
using Content.Shared.CF.GOAP;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Storage;

namespace Content.Server.CF.GOAP.Society.Steps;

/// <summary>
/// Walks to a seedbed nobody has looked at for a while and looks: what grows there, whether it is ripe, and how much
/// water it has. This is the only way the tribe learns any of that. What it finds wrong it remembers, and tells the others.
/// </summary>
public sealed partial class CFGOAPInspectSoilStepSystem : CFGOAPErrandStepSystem
{
    protected override CFGOAPStep Kind => CFGOAPStep.InspectSoil;

    protected override TimeSpan Dwell => TimeSpan.FromSeconds(1.5);

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        return Society.TryFindPlot(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), CFPlotNeed.Inspect, out target);
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        var tribe = errand.Tribe.Comp;
        var record = Society.Look(tribe, target);
        if (record.Ready)
            Tribes.Remember(errand.Uid, Loc.GetString("cf-tribe-memory-soil-ready"));
        else if (record.Planted && record.Water < tribe.DryBelow)
            Tribes.Remember(errand.Uid, Loc.GetString("cf-tribe-memory-soil-dry"));

        return true;
    }
}

/// <summary>
/// Takes a bucket, fills it at the tribe's water if it is empty, and pours it on the crop in a dry seedbed. The bucket
/// is put down by the bed afterwards, so its hands are free again.
/// </summary>
public sealed partial class CFGOAPWaterSoilStepSystem : CFGOAPErrandStepSystem
{
    /// <summary>Less than this in the bucket is not worth the walk to the bed.</summary>
    private static readonly FixedPoint2 WorthPouring = FixedPoint2.New(10);

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private CFGOAPDrinkStepSystem _drink = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.WaterSoil;

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        return Society.TryFindPlot(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), CFPlotNeed.Water, out target);
    }

    protected override EntityUid? PickTool(CFErrand errand, EntityUid target)
    {
        return Society.TryFindBucket(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), out var bucket)
            ? bucket
            : null;
    }

    protected override EntityUid? Detour(CFErrand errand, EntityUid target)
    {
        if (errand.Social.Tool is not { } bucket
            || !_solutions.TryGetDrainableSolution(bucket, out _, out var held)
            || held.Volume >= WorthPouring)
            return null;

        return _drink.TryNearest(errand, errand.Tribe.Comp.Waters, out var water) ? water : null;
    }

    protected override void AtDetour(CFErrand errand, EntityUid detour)
    {
        if (errand.Social.Tool is not { } bucket
            || !_solutions.TryGetRefillableSolution(bucket, out var into, out var held)
            || !_solutions.TryGetDrainableSolution(detour, out var from, out _))
            return;

        var drawn = _solutions.Drain(detour, from.Value, held.AvailableVolume);
        _solutions.TryAddSolution(into.Value, drawn);

        // A dry well would otherwise hold it here for good.
        if (held.Volume < WorthPouring)
            errand.Social.Errand = null;
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        // The water goes to the crop, which drinks it from its soil over the next while.
        if (errand.Social.Tool is not { } bucket
            || Society.PlantOn(target) is not { } crop
            || !_solutions.TryGetDrainableSolution(bucket, out var from, out var held)
            || !_solutions.TryGetRefillableSolution(crop, out var soil, out var ground))
            return true;

        var poured = _solutions.Drain(bucket, from.Value, FixedPoint2.Min(held.Volume, ground.AvailableVolume));
        _solutions.TryAddSolution(soil.Value, poured);
        Hands.TryDrop(errand.Uid, bucket);
        Society.Look(errand.Tribe.Comp, target);
        return true;
    }
}

/// <summary>
/// Takes a seed and plants it in a seedbed that was empty when last looked at, as a player does. A seed lying about or
/// in hand comes first; with none, it fetches one from a store the tribe knows holds seeds.
/// </summary>
public sealed partial class CFGOAPPlantSeedStepSystem : CFGOAPErrandStepSystem
{
    [Dependency] private CFFarmingSystem _farming = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.PlantSeed;

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        return Society.TryFindPlot(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), CFPlotNeed.Plant, out target);
    }

    protected override EntityUid? PickTool(CFErrand errand, EntityUid target)
    {
        return Society.TryFindSeed(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), out var seed) ? seed : null;
    }

    /// <summary>With no seed to hand, the way goes past the store that holds some.</summary>
    protected override EntityUid? Detour(CFErrand errand, EntityUid target)
    {
        if (errand.Social.Tool != null)
            return null;

        return Society.TryFindSeedStore(errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), out var store) ? store : null;
    }

    protected override void AtDetour(CFErrand errand, EntityUid detour)
    {
        var tribe = errand.Tribe.Comp;
        Tribes.LookInto(tribe, detour);
        if (TryComp(detour, out StorageComponent? storage))
        {
            foreach (var item in storage.Container.ContainedEntities)
            {
                if (!HasComp<CFSeedComponent>(item) || !Hands.TryPickupAnyHand(errand.Uid, item))
                    continue;

                Tribes.NoteTaken(tribe, detour, item);
                errand.Social.Tool = item;
                return;
            }
        }

        // Somebody took them, or the count was wrong. Nothing to plant this time.
        errand.Social.Errand = null;
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        if (errand.Social.Tool is { } seed
            && TryComp(seed, out CFSeedComponent? packet)
            && Hands.IsHolding(errand.Uid, seed))
            _farming.TryPlant((seed, packet), Transform(target).Coordinates, errand.Uid);

        Society.Look(errand.Tribe.Comp, target);
        return true;
    }
}

/// <summary>Picks a ripe crop by hand. What it picks, crop and seeds, falls at its feet for the next errand.</summary>
public sealed partial class CFGOAPHarvestStepSystem : CFGOAPErrandStepSystem
{
    [Dependency] private CFFarmingSystem _farming = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Harvest;

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        return Society.TryFindPlot(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), CFPlotNeed.Harvest, out target);
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        if (Society.PlantOn(target) is { } crop && TryComp(crop, out CFPlantGatherableComponent? gatherable))
            _farming.Harvest((crop, gatherable));

        Society.Look(errand.Tribe.Comp, target);
        return true;
    }
}
