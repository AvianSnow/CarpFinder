using Content.Server.CF.GOAP.Influence;
using Content.Server.CF.GOAP.Sensors;
using Content.Server.CF.GOAP.Steering;
using Content.Server.CF.Temperature;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Botany.Traits.Components;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.Farming;
using Content.Shared.CF.Gathering;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Harvest;
using Content.Shared.CF.Items;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Temperature.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Society;

/// <summary>What a seedbed needs, as far as the tribe knows from when it last looked.</summary>
public enum CFPlotNeed : byte
{
    Inspect,
    Water,
    Plant,
    Harvest,
}

/// <summary>
/// What a tribe member knows about its needs, its tribe's food and plots, and the strangers in front of it. The
/// errand steps use the same lookups to act, so what the sensor promised is what the step finds.
/// A plot's state is never read from the plot here: only from what was seen at the last look.
/// </summary>
public sealed partial class CFGOAPSocietySensorSystem : EntitySystem
{
    /// <summary>How far it spots food, seeds, buckets and tribemates.</summary>
    public const float SightTiles = 10f;

    private static readonly ProtoId<TagPrototype> RawTag = "Raw";

    /// <summary>An earth wall, which a gatherer digs dirt out of by hand.</summary>
    private const string DirtWall = "CFWallDirt";

    private static readonly HashSet<string> LifeGoals = new() { "ShareFood", "Socialize", "StockFood", "TendCrops", "KeepNest" };

    [Dependency] private CFGOAPInfluenceMapSystem _influence = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private CFToolWorkSystem _toolWork = default!;
    [Dependency] private Content.Server.CF.Farming.CFFarmingSystem _farming = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private CFMixIntoSystem _mix = default!;
    [Dependency] private CFHarvestSystem _harvest = default!;
    [Dependency] private CFFireplaceSystem _fireplaces = default!;
    [Dependency] private CFGOAPItemSensorSystem _items = default!;
    [Dependency] private CFGOAPSteeringSystem _steering = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;
    [Dependency] private CFGOAPPackSystem _pack = default!;

    [SubscribeLocalEvent(after: [typeof(CFGOAPSightSensorSystem)])]
    private void OnSense(ref CFGOAPSenseEvent args)
    {
        var uid = args.Creature.Owner;
        var goap = args.Creature.Comp;
        if (!TryComp(uid, out CFGOAPSocialComponent? social) || !_tribes.TryGetTribe(uid, out var tribe))
            return;

        var data = tribe.Comp;
        var was = (CFGOAPFact) goap.Facts;
        var busy = args.Has(CFGOAPFact.TargetVisible);

        if (busy && goap.Target is { } target && !HasComp<CFGOAPSocialComponent>(target)
            && _tribes.Meet(tribe, uid, target) == CFTribeStance.Parley)
            args.Facts |= CFGOAPFact.Parleying;

        // A goal the language model picked never outranks an enemy in sight.
        if (busy && goap.ForcedGoal is { } forced && LifeGoals.Contains(forced))
            goap.ForcedGoal = null;

        if (Needs(uid, SatiationSystem.Hunger, (was & CFGOAPFact.Hungry) != 0, data))
            args.Facts |= CFGOAPFact.Hungry;

        if (data.Waters.Count > 0 && Needs(uid, SatiationSystem.Thirst, (was & CFGOAPFact.Thirsty) != 0, data))
            args.Facts |= CFGOAPFact.Thirsty;

        // A hand holding the tool of the errand it is on, such as the knife for a carcass, is as good as free, or the
        // plan would change the moment it picked the tool up.
        var freeHand = _hands.CountFreeHands(uid) > 0 || social.Tool is { } tool && _hands.IsHolding(uid, tool);

        // A loaf put down to be cut is still its food, or the plan would change under the knife.
        var hasFood = _tribes.TryHeldFood(uid, out var food)
                      || social.Working is { } working && !TerminatingOrDeleted(working) && _tribes.IsFood(working) && (food = working) == working;

        // An ingredient carried to the cook's pan is the pan's, not food to put away.
        if (hasFood && social.Chore == CFChoreKind.LoadCooker && social.Tool == food)
            hasFood = false;

        if (hasFood && IsWanted(uid, data, args.Here, food))
        {
            args.Facts |= CFGOAPFact.HasFood;
            if (_tribes.Stage(food) != CFFoodStage.Ready)
                args.Facts |= CFGOAPFact.FoodRaw;

            if (!args.Has(CFGOAPFact.Hungry) && TryFindHungryMate(uid, social, tribe, args.Here, out _))
                args.Facts |= CFGOAPFact.MateHungry;
        }
        else if (freeHand)
        {
            if (TryFindLooseFood(uid, data, args.Here, out _))
                args.Facts |= CFGOAPFact.LooseFood;

            // A fed cook looks to the stores for something to work on, unless it found nothing there a moment ago.
            if (!args.Has(CFGOAPFact.Hungry) && _tribes.Does(tribe, uid, CFTribeJob.Cook))
            {
                if ((StoredWorkable(data) > 0 || PackedWorkable(uid, data) > 0) && HasAnyStation(data) && _timing.CurTime >= social.NextIngredientLook)
                    args.Facts |= CFGOAPFact.StoredFood;
            }
            // Known food, known ingredients it can work on, or, when hungry, a chest nobody has looked into for a while.
            else if (data.FoodStock > 0
                || StoredIngredients(data) > 0 && HasAnyStation(data)
                || args.Has(CFGOAPFact.Hungry) && TryFindUncheckedStore(data, args.Here, out _))
                args.Facts |= CFGOAPFact.StoredFood;
        }

        SensePack(uid, tribe, data, args.Here, ref args);

        if (TryFindPlot(uid, data, args.Here, CFPlotNeed.Inspect, out _))
            args.Facts |= CFGOAPFact.SoilUnchecked;

        if (TryFindPlot(uid, data, args.Here, CFPlotNeed.Harvest, out _))
            args.Facts |= CFGOAPFact.CropReady;

        if (data.Waters.Count > 0
            && TryFindPlot(uid, data, args.Here, CFPlotNeed.Water, out _)
            && TryFindBucket(uid, data, args.Here, out _))
            args.Facts |= CFGOAPFact.SoilDry;

        if (TryFindPlot(uid, data, args.Here, CFPlotNeed.Plant, out _)
            && (TryFindSeed(uid, data, args.Here, out _) || _hands.CountFreeHands(uid) > 0 && TryFindSeedStore(data, args.Here, out _)))
            args.Facts |= CFGOAPFact.CanPlant;

        if (TryFindChore(uid, data, args.Here, out _, out _))
            args.Facts |= CFGOAPFact.NestUntended;

        if (!busy && _timing.CurTime >= social.NextChat && TryFindChatMate(uid, social, tribe, args.Here, out _))
            args.Facts |= CFGOAPFact.WantsChat;
    }

    /// <summary>
    /// A member that carries food home (a farmer or a gatherer) fills its pack while more lies about, and carries the
    /// pack home once nothing is left to pick up or the pack is full. A hungry member does neither: it eats.
    /// The pack is never unloaded into itself: a store other than the pack has to have room, or it stays packed.
    /// </summary>
    private void SensePack(
        EntityUid uid,
        Entity<CFGOAPTribeComponent> tribe,
        CFGOAPTribeComponent data,
        MapCoordinates here,
        ref CFGOAPSenseEvent args)
    {
        if (args.Has(CFGOAPFact.Hungry)
            || !_pack.TryGetPack(uid, out _)
            || !_tribes.Does(tribe, uid, CFTribeJob.Gatherer) && !_tribes.Does(tribe, uid, CFTribeJob.Farmer))
            return;

        var more = TryFindLooseFood(uid, data, here, out var next);
        if (args.Has(CFGOAPFact.HasFood))
        {
            // Only what is in a hand: a loaf put down to be cut is not stowed.
            if (more && _tribes.TryHeldFood(uid, out var held) && next != held && _pack.CanStow(uid, held))
                args.Facts |= CFGOAPFact.CanStowFood;

            return;
        }

        if (!_tribes.TryPackedFood(uid, out var packed))
            return;

        // Still room for what lies about: picking it up comes first.
        if (more && _pack.CanStow(uid, next))
            return;

        if (_tribes.TryFindStore(data, packed, here, out _))
            args.Facts |= CFGOAPFact.PackLoaded;
    }

    /// <summary>Below the tribe's mark it needs something, and once it has started it goes on until it is full.</summary>
    private bool Needs(EntityUid uid, ProtoId<Content.Shared.Nutrition.Prototypes.SatiationTypePrototype> type, bool already, CFGOAPTribeComponent tribe)
    {
        return _tribes.Share(uid, type) is { } share && share < (already ? tribe.FullAbove : tribe.NeedBelow);
    }

    public bool IsRaw(EntityUid food)
    {
        return _tags.HasTag(food, RawTag) && HasComp<TemperatureComponent>(food);
    }

    /// <summary>Food worth picking up: it can be eaten as it is, or the tribe has what its next step needs.</summary>
    public bool IsWanted(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, EntityUid food)
    {
        return _tribes.IsEdible(food) || TryFindStation(uid, tribe, here, food, out _);
    }

    /// <summary>
    /// Where the next step with this food is done: the mortar for wheat, water for flour, the fire for dough or raw
    /// meat, the knife for a loaf. False when the food is ready, is not food, or the tribe lacks the thing.
    /// </summary>
    public bool TryFindStation(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, EntityUid food, out EntityUid station)
    {
        station = default;
        switch (_tribes.Stage(food))
        {
            case CFFoodStage.Grind:
                return TryNearestFree(uid, tribe, here, tribe.Mortars, null, out station);
            case CFFoodStage.Mix:
                if (!TryComp(food, out CFMixIntoComponent? mix))
                    return false;

                var ingredient = new Entity<CFMixIntoComponent>(food, mix);
                return TryNearestFree(uid, tribe, here, tribe.Waters, water => _mix.HasEnough(ingredient, water), out station)
                       || TryFindLoose<RefillableSolutionComponent>(uid, tribe, here, bucket => IsBucket(bucket) && _mix.HasEnough(ingredient, bucket), out station, out _);
            case CFFoodStage.Cook:
                return _tribes.TryGetFire(tribe, out station);
            case CFFoodStage.Slice:
                return TryNearestFree(uid, tribe, here, tribe.Knives, null, out station);
            default:
                return false;
        }
    }

    /// <summary>The nearest store nobody has looked into, or the survey counted, for <c>InspectEvery</c>.</summary>
    public bool TryFindUncheckedStore(CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid store)
    {
        var now = _timing.CurTime;
        return TryFindStoreWith(tribe, here, record => now >= record.At + tribe.InspectEvery, out store);
    }

    private bool HasAnyStation(CFGOAPTribeComponent tribe)
    {
        return tribe.Mortars.Count > 0 || tribe.Waters.Count > 0 || tribe.Knives.Count > 0 || _tribes.TryGetFire(tribe, out _);
    }

    private static int StoredIngredients(CFGOAPTribeComponent tribe)
    {
        var count = 0;
        foreach (var record in tribe.Stock.Values)
        {
            count += record.Ingredients;
        }

        return count;
    }

    private static int StoredWorkable(CFGOAPTribeComponent tribe)
    {
        var count = 0;
        foreach (var store in tribe.Stores)
        {
            if (tribe.Stock.TryGetValue(store, out var record))
                count += record.Workable;
        }

        return count;
    }

    /// <summary>What the tribe knows is in this member's own pack that can be worked on.</summary>
    private int PackedWorkable(EntityUid uid, CFGOAPTribeComponent tribe)
    {
        return _tribes.TryGetPack(uid, out var pack) && tribe.Stock.TryGetValue(pack, out var record) ? record.Workable : 0;
    }

    private bool TryNearestFree(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, List<EntityUid> candidates, Func<EntityUid, bool>? filter, out EntityUid found)
    {
        found = default;
        var nearest = float.MaxValue;
        foreach (var candidate in candidates)
        {
            // One in its own hand is the nearest of all. One in anyone else's is spoken for.
            if (TerminatingOrDeleted(candidate)
                || _containers.IsEntityInContainer(candidate) && !_hands.IsHolding(uid, candidate)
                || !_tribes.IsFree(tribe, candidate, uid)
                || filter != null && !filter(candidate))
                continue;

            var at = _transform.GetMapCoordinates(candidate);
            var distance = (at.Position - here.Position).Length();
            if (at.MapId != here.MapId || distance >= nearest)
                continue;

            nearest = distance;
            found = candidate;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// Writes down what a seedbed looks like now: whether something grows in it, whether it is ripe, and how much water
    /// the crop has, in it and waiting in its soil. Only called by a member standing at it.
    /// </summary>
    public CFSoilRecord Look(CFGOAPTribeComponent tribe, EntityUid plot)
    {
        var record = new CFSoilRecord { At = _timing.CurTime, Water = 1f };
        if (PlantOn(plot) is { } crop && TryComp(crop, out CFPlantComponent? plant))
        {
            record.Planted = true;
            record.Ready = TryComp(crop, out CFPlantGatherableComponent? gatherable) && _farming.CanHarvest((crop, gatherable));

            // The crop's own store of water, or what is poured in and not yet drunk: dry only when both are low.
            var held = plant.ResourceMax > 0f ? plant.Resource / plant.ResourceMax : 1f;
            var waiting = 0f;
            if (_solutions.TryGetRefillableSolution(crop, out _, out var soil) && soil.MaxVolume > 0)
                waiting = (float) (soil.Volume / soil.MaxVolume);

            record.Water = MathF.Max(held, waiting);
        }

        tribe.Soil[plot] = record;
        return record;
    }

    /// <summary>The crop growing in a seedbed: anything with <c>CFPlant</c> anchored on its tile. Null with none.</summary>
    public EntityUid? PlantOn(EntityUid plot)
    {
        var xform = Transform(plot);
        if (xform.GridUid is not { } grid || !TryComp(grid, out Robust.Shared.Map.Components.MapGridComponent? gridComp))
            return null;

        var anchored = _maps.GetAnchoredEntities(grid, gridComp, _maps.CoordinatesToTile(grid, gridComp, xform.Coordinates));
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<CFPlantComponent>(other) && !TerminatingOrDeleted(other))
                return other;
        }

        return null;
    }

    /// <summary>The nearest plot that needs this, going by what was last seen, and that nobody else is on their way to.</summary>
    public bool TryFindPlot(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, CFPlotNeed need, out EntityUid plot)
    {
        plot = default;
        var nearest = float.MaxValue;
        var now = _timing.CurTime;
        foreach (var candidate in tribe.Plots)
        {
            if (TerminatingOrDeleted(candidate) || !_tribes.IsFree(tribe, candidate, uid))
                continue;

            var known = tribe.Soil.TryGetValue(candidate, out var record) && now < record.At + tribe.InspectEvery;
            var wanted = need switch
            {
                CFPlotNeed.Inspect => !known,
                CFPlotNeed.Water => known && record!.Planted && record.Water < tribe.DryBelow,
                CFPlotNeed.Plant => known && !record!.Planted,
                CFPlotNeed.Harvest => known && record!.Ready,
                _ => false,
            };
            if (!wanted)
                continue;

            var distance = (_transform.GetMapCoordinates(candidate).Position - here.Position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            plot = candidate;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// Food lying in sight that nobody else is going for, and that the tribe can eat or work on. A carcass counts,
    /// when the tribe has a knife to butcher it with: its meat is the food.
    /// </summary>
    public bool TryFindLooseFood(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid food)
    {
        var found = TryFindLoose<ItemComponent>(uid, tribe, here, item => IsWanted(uid, tribe, here, item), out food, out var distance);
        if (!TryFindButcherKnife(uid, tribe, here, out _)
            || !TryFindLoose<CFHarvestableComponent>(uid, tribe, here, IsCarcass, out var carcass, out var nearer)
            || found && nearer >= distance)
            return found;

        food = carcass;
        return true;
    }

    /// <summary>A dead animal with its parts still in it.</summary>
    public bool IsCarcass(EntityUid uid)
    {
        return TryComp(uid, out CFHarvestableComponent? harvestable) && _harvest.IsHarvestable((uid, harvestable));
    }

    /// <summary>A survival knife in hand, or lying about the nest.</summary>
    public bool TryFindButcherKnife(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid knife)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!HasComp<CFHarvestToolComponent>(held))
                continue;

            knife = held;
            return true;
        }

        return TryNearestFree(uid, tribe, here, tribe.Butchers, null, out knife);
    }

    /// <summary>A bucket in hand, or one lying in sight.</summary>
    public bool TryFindBucket(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid bucket)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!IsBucket(held))
                continue;

            bucket = held;
            return true;
        }

        bucket = default;
        return _hands.CountFreeHands(uid) > 0 && TryFindLoose<RefillableSolutionComponent>(uid, tribe, here, IsBucket, out bucket, out _);
    }

    private bool IsBucket(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid)
               && HasComp<RefillableSolutionComponent>(uid)
               && _solutions.TryGetDrainableSolution(uid, out _, out _);
    }

    /// <summary>A seed in hand, or one lying in sight.</summary>
    public bool TryFindSeed(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid seed)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!HasComp<CFSeedComponent>(held))
                continue;

            seed = held;
            return true;
        }

        seed = default;
        return _hands.CountFreeHands(uid) > 0 && TryFindLoose<CFSeedComponent>(uid, tribe, here, null, out seed, out _);
    }

    /// <summary>The nearest of the tribe's stores that it knows holds seeds.</summary>
    public bool TryFindSeedStore(CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid store)
    {
        return TryFindStoreWith(tribe, here, record => record.Seeds > 0, out store);
    }

    /// <summary>A log or coal in hand, or lying in sight with a hand free for it. Planks are never burnt.</summary>
    public bool TryFindFuel(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid fuel)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!_tribes.IsFirewood(held))
                continue;

            fuel = held;
            return true;
        }

        fuel = default;
        return _hands.CountFreeHands(uid) > 0 && TryFindLoose<ItemComponent>(uid, tribe, here, _tribes.IsFirewood, out fuel, out _);
    }

    /// <summary>The nearest store whose record passes, as far as the tribe knows.</summary>
    public bool TryFindStoreWith(CFGOAPTribeComponent tribe, MapCoordinates here, Func<CFStoreRecord, bool> wanted, out EntityUid store)
    {
        store = default;
        var nearest = float.MaxValue;
        foreach (var (candidate, record) in tribe.Stock)
        {
            if (TerminatingOrDeleted(candidate) || !wanted(record))
                continue;

            var distance = (_transform.GetMapCoordinates(candidate).Position - here.Position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            store = candidate;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// The tribe's fire wants feeding: it is out, or it is nearly through what it has. Only when there is fuel to hand,
    /// in sight or in a store.
    /// </summary>
    public bool TryFindHungryFire(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid fire)
    {
        fire = default;
        var haveFuel = TryFindFuel(uid, tribe, here, out _) || TryFindStoreWith(tribe, here, record => record.Fuel > 0, out _);
        if (!haveFuel)
            return false;

        var nearest = float.MaxValue;
        foreach (var candidate in tribe.Fires)
        {
            if (TerminatingOrDeleted(candidate) || !TryComp(candidate, out CFFireplaceComponent? fireplace))
                continue;

            var hearth = new Entity<CFFireplaceComponent>(candidate, fireplace);
            if (!_fireplaces.NeedsFuel(hearth, tribe.LowFuel))
                continue;

            var distance = (_transform.GetMapCoordinates(candidate).Position - here.Position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            fire = candidate;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// Something about the nest to see to, nearest first: a fire wanting fuel, rubbish or a puddle within the nest,
    /// a coin or a potion lying loose with a store to put it in, or something in its own hand that nobody can use.
    /// </summary>
    public bool TryFindChore(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid chore, out CFChoreKind kind)
    {
        chore = default;
        kind = CFChoreKind.None;
        if (!_tribes.TryGetTribe(uid, out var ent))
            return false;

        // The cook's fire before anything, and only while there is something to cook. One with a log in hand goes straight to it.
        if (_tribes.Does(uid, CFTribeJob.Cook) && HasCooking(uid, tribe) && TryFindHungryFire(uid, tribe, here, out var fire))
        {
            chore = fire;
            kind = CFChoreKind.FeedFire;
            return true;
        }

        // Its own hands next: put away what it cannot use, before anything else. A worker's hatchet is the order's.
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (_tribes.IsRubbish(held))
            {
                chore = held;
                kind = CFChoreKind.Rubbish;
                return true;
            }

            if (_tribes.IsValuable(held) || _tribes.IsFuel(held) || _tribes.IsFood(held) && !IsWanted(uid, tribe, here, held))
            {
                chore = held;
                kind = CFChoreKind.Valuable;
                return true;
            }
        }

        if (TryFindOrderChore(uid, ent, here, out chore, out kind))
            return true;

        if (_tribes.Does(uid, CFTribeJob.Cook)
            && TryComp(uid, out CFGOAPSocialComponent? social)
            && TryFindCookChore(uid, tribe, here, social, out chore, out kind))
            return true;

        // Rubbish, puddles and loose valuables are the builder's.
        if (tribe.Nest is not { } nestCoords || !_tribes.Does(uid, CFTribeJob.Builder))
            return false;

        var nest = _transform.ToMapCoordinates(nestCoords);
        if (nest.MapId != here.MapId)
            return false;

        bool InNest(EntityUid thing)
        {
            return (_transform.GetMapCoordinates(thing).Position - nest.Position).Length() <= tribe.NestTiles;
        }

        var nearest = float.MaxValue;
        if (TryFindLoose<PuddleComponent>(uid, tribe, here, InNest, out var puddle, out var distance))
        {
            chore = puddle;
            kind = CFChoreKind.Puddle;
            nearest = distance;
        }

        if (_hands.CountFreeHands(uid) == 0)
            return nearest < float.MaxValue;

        if (TryFindLoose<ItemComponent>(uid, tribe, here, item => InNest(item) && _tribes.IsRubbish(item), out var rubbish, out distance)
            && distance < nearest)
        {
            chore = rubbish;
            kind = CFChoreKind.Rubbish;
            nearest = distance;
        }

        if (tribe.Stores.Count > 0
            && TryFindLoose<ItemComponent>(uid, tribe, here, item => InNest(item) && _tribes.IsValuable(item) && _tribes.TryFindStore(tribe, item, here, out _), out var valuable, out distance)
            && distance < nearest)
        {
            chore = valuable;
            kind = CFChoreKind.Valuable;
            nearest = distance;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>
    /// The work orders' part of the chores: the leader gives out an order, a worker works on its own and reports it
    /// done, and a farmer with nowhere to sow asks the leader for farmland.
    /// </summary>
    private bool TryFindOrderChore(EntityUid uid, Entity<CFGOAPTribeComponent> ent, MapCoordinates here, out EntityUid chore, out CFChoreKind kind)
    {
        chore = default;
        kind = CFChoreKind.None;
        var tribe = ent.Comp;
        if (tribe.Leader is not { } leader)
            return false;

        if (uid == leader && _tribes.OrderToTell(ent, out var worker) != null)
        {
            chore = worker;
            kind = CFChoreKind.TellOrder;
            return true;
        }

        // A worker may hold more than one order: it reports the first that is done, else works on the first it can.
        foreach (var order in tribe.Orders)
        {
            if (order.State != CFWorkOrderState.Told || order.Worker != uid || !OrderDone(tribe, order))
                continue;

            chore = leader;
            kind = CFChoreKind.Report;
            return true;
        }

        foreach (var order in tribe.Orders)
        {
            if (order.State != CFWorkOrderState.Told || order.Worker != uid)
                continue;

            switch (order.Kind)
            {
                case CFWorkOrderKind.FetchDirt when TryFindDirt(uid, tribe, here, out chore):
                    kind = CFChoreKind.FetchDirt;
                    return true;
                case CFWorkOrderKind.FetchWood when TryFindWood(uid, tribe, here, out chore):
                    kind = CFChoreKind.FetchWood;
                    return true;
                case CFWorkOrderKind.BuildSeedbed when TryFindBuildStop(uid, tribe, here, out chore):
                    kind = CFChoreKind.BuildSeedbed;
                    return true;
            }
        }

        if (NeedsFarmland(uid, ent, here))
        {
            chore = leader;
            kind = CFChoreKind.Report;
            return true;
        }

        return false;
    }

    /// <summary>Whether what the order asked for is there, so its worker can say so.</summary>
    public bool OrderDone(CFGOAPTribeComponent tribe, CFWorkOrder order)
    {
        return order.Kind switch
        {
            CFWorkOrderKind.FetchDirt => StoredDirt(tribe) >= 1,
            CFWorkOrderKind.FetchWood => _tribes.StoredFirewood(tribe) >= tribe.WoodWanted,
            _ => false,
        };
    }

    /// <summary>
    /// A farmer with seed to sow and no empty seedbed for it, in a camp with fewer beds than it may have, and nothing
    /// asked for already: it goes and tells its leader it needs farmland.
    /// </summary>
    public bool NeedsFarmland(EntityUid uid, Entity<CFGOAPTribeComponent> ent, MapCoordinates here)
    {
        var tribe = ent.Comp;
        return _tribes.Does(uid, CFTribeJob.Farmer)
               && _tribes.MayOrder(tribe, CFWorkOrderKind.FetchDirt)
               && _tribes.MayOrder(tribe, CFWorkOrderKind.BuildSeedbed)
               && tribe.Plots.Count < tribe.BedsPerMember * _tribes.Members(ent).Count
               && !TryFindPlot(uid, tribe, here, CFPlotNeed.Plant, out _)
               && !TryFindPlot(uid, tribe, here, CFPlotNeed.Inspect, out _)
               && (TryFindSeed(uid, tribe, here, out _) || TryFindSeedStore(tribe, here, out _));
    }

    /// <summary>A dirt block lying in sight, or else an earth wall within the nest to dig one out of.</summary>
    public bool TryFindDirt(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid dirt)
    {
        if (_hands.CountFreeHands(uid) > 0 && TryFindLoose<ItemComponent>(uid, tribe, here, _tribes.IsDirt, out dirt, out _))
            return true;

        return TryFindNestStructure(uid, tribe, here, wall => Prototype(wall)?.ID == DirtWall, out dirt);
    }

    /// <summary>A log lying in sight, or else a tree within the nest to fell, when the tribe has a hatchet to fell it with.</summary>
    public bool TryFindWood(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid wood)
    {
        if (_hands.CountFreeHands(uid) > 0 && TryFindLoose<ItemComponent>(uid, tribe, here, _tribes.IsFirewood, out wood, out _))
            return true;

        wood = default;
        return TryFindHatchet(uid, tribe, here, out _)
               && TryFindNestStructure(uid, tribe, here, tree => TryComp(tree, out CFWorkableComponent? work) && work.Kind == CFToolWork.Chop, out wood);
    }

    /// <summary>A tool that fells trees, in hand or lying in sight.</summary>
    public bool TryFindHatchet(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid hatchet)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!_toolWork.Does(held, CFToolWork.Chop))
                continue;

            hatchet = held;
            return true;
        }

        hatchet = default;
        return _hands.CountFreeHands(uid) > 0
               && TryFindLoose<CFWorkToolComponent>(uid, tribe, here, tool => _toolWork.Does(tool, CFToolWork.Chop), out hatchet, out _);
    }

    /// <summary>
    /// Where the builder goes next: the store with two planks and a dirt block while it has not taken them, then the
    /// seedbed the new one goes beside, or the fire when there is none.
    /// </summary>
    public bool TryFindBuildStop(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid stop)
    {
        stop = default;
        if (!TryComp(uid, out CFGOAPSocialComponent? social))
            return false;

        if (!social.HasBedMaterials)
            return TryFindStoreWith(tribe, here, record => record.Planks >= 2 && record.Dirt >= 1, out stop);

        var nearest = float.MaxValue;
        foreach (var bed in tribe.Plots)
        {
            if (TerminatingOrDeleted(bed))
                continue;

            var distance = (_transform.GetMapCoordinates(bed).Position - here.Position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            stop = bed;
        }

        if (nearest < float.MaxValue)
            return true;

        // The first bed goes by the fire, lit or not.
        foreach (var hearth in tribe.Fires)
        {
            if (TerminatingOrDeleted(hearth))
                continue;

            stop = hearth;
            return true;
        }

        return false;
    }

    private int StoredDirt(CFGOAPTribeComponent tribe)
    {
        // Packs count, as for wood.
        var count = 0;
        foreach (var (store, record) in tribe.Stock)
        {
            if (!TerminatingOrDeleted(store))
                count += record.Dirt;
        }

        return count;
    }

    /// <summary>Something anchored within the nest that passes, nearest first, and that nobody else is working on.</summary>
    private bool TryFindNestStructure(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, Func<EntityUid, bool> wanted, out EntityUid found)
    {
        found = default;
        if (tribe.Nest is not { } nestCoords)
            return false;

        var nest = _transform.ToMapCoordinates(nestCoords);
        var nearest = float.MaxValue;
        foreach (var candidate in _lookup.GetEntitiesInRange<Content.Server.Destructible.DestructibleComponent>(nest, tribe.NestTiles, LookupFlags.Static))
        {
            var thing = candidate.Owner;
            if (!wanted(thing) || !_tribes.IsFree(tribe, thing, uid))
                continue;

            var distance = (_transform.GetMapCoordinates(thing).Position - here.Position).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            found = thing;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>The cook has something to cook: food to work on in the stores, or in its own hand.</summary>
    private bool HasCooking(EntityUid uid, CFGOAPTribeComponent tribe)
    {
        return StoredWorkable(tribe) > 0
               || _tribes.TryHeldFood(uid, out var food) && _tribes.Stage(food) != CFFoodStage.Ready
               || IsCooking(tribe);
    }

    private bool TryFindLoose<T>(
        EntityUid uid,
        CFGOAPTribeComponent tribe,
        MapCoordinates here,
        Func<EntityUid, bool>? filter,
        out EntityUid item,
        out float nearest)
        where T : IComponent
    {
        item = default;
        nearest = float.MaxValue;
        foreach (var candidate in _lookup.GetEntitiesInRange<T>(here, SightTiles))
        {
            var found = candidate.Owner;
            if (_containers.IsEntityInContainer(found)
                || filter != null && !filter(found)
                || !_tribes.IsFree(tribe, found, uid))
                continue;

            var at = _transform.GetMapCoordinates(found);
            if (_steering.IsDangerous(at))
                continue;

            var distance = (at.Position - here.Position).Length();
            if (distance >= nearest || !_influence.CanLocate(uid, found) || !_examine.InRangeUnOccluded(uid, found, SightTiles))
                continue;

            nearest = distance;
            item = found;
        }

        return nearest < float.MaxValue;
    }

    /// <summary>A tribemate in sight who has said it is hungry and holds nothing to eat. The one a language model named comes first.</summary>
    public bool TryFindHungryMate(
        EntityUid uid,
        CFGOAPSocialComponent social,
        Entity<CFGOAPTribeComponent> tribe,
        MapCoordinates here,
        out EntityUid mate)
    {
        return TryFindMate(uid, social, tribe, here, IsHungry, out mate);
    }

    private bool IsHungry(EntityUid mate)
    {
        return TryComp(mate, out CFGOAPComponent? goap)
               && CFGOAPSystem.Knows(goap, CFGOAPFact.Hungry)
               && !_tribes.TryHeldFood(mate, out _);
    }

    /// <summary>A tribemate in sight to talk to.</summary>
    public bool TryFindChatMate(
        EntityUid uid,
        CFGOAPSocialComponent social,
        Entity<CFGOAPTribeComponent> tribe,
        MapCoordinates here,
        out EntityUid mate,
        Func<EntityUid, bool>? eligible = null)
    {
        return TryFindMate(uid, social, tribe, here, eligible, out mate);
    }

    private bool TryFindMate(
        EntityUid uid,
        CFGOAPSocialComponent social,
        Entity<CFGOAPTribeComponent> tribe,
        MapCoordinates here,
        Func<EntityUid, bool>? filter,
        out EntityUid mate)
    {
        mate = default;
        var nearest = float.MaxValue;
        foreach (var candidate in _tribes.Members(tribe))
        {
            if (candidate == uid || filter != null && !filter(candidate) || !_tribes.IsFree(tribe.Comp, candidate, uid))
                continue;

            var at = _transform.GetMapCoordinates(candidate);
            var distance = (at.Position - here.Position).Length();
            if (at.MapId != here.MapId || distance > SightTiles || !_influence.CanLocate(uid, candidate) || !_examine.InRangeUnOccluded(uid, candidate, SightTiles))
                continue;

            // Whoever it was told to go to wins over whoever is nearest.
            if (candidate == social.Preferred)
            {
                mate = candidate;
                return true;
            }

            if (distance >= nearest)
                continue;

            nearest = distance;
            mate = candidate;
        }

        return nearest < float.MaxValue;
    }
}
