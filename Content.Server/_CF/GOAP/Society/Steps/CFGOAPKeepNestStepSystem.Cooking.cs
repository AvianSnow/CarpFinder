using Content.Server.CF.Cooking;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.GOAP;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Storage;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society.Steps;

/// <summary>
/// The cook at work with a pot, pan or pie plate: an ingredient carried to it, water poured in, the cooker set on the
/// fire, the dish taken off and served. Which of these comes next is <see cref="CFGOAPSocietySensorSystem.TryFindCookChore"/>.
/// </summary>
public sealed partial class CFGOAPKeepNestStepSystem
{
    /// <summary>A soup's water, poured in at once.</summary>
    private static readonly FixedPoint2 SoupWater = FixedPoint2.New(20);

    /// <summary>How long a pie takes to cut.</summary>
    private static readonly TimeSpan CutTime = TimeSpan.FromSeconds(2);

    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private CFCookerSystem _cooker = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>
    /// What the cook needs in hand: the ingredient, the bucket, the plate or the knife. When the ingredient or plate is
    /// in a store, the store becomes the detour and nothing is in hand yet.
    /// </summary>
    private EntityUid? CookTool(CFErrand errand, EntityUid target)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        var here = Xform.GetMapCoordinates(uid);
        switch (social.Chore)
        {
            case CFChoreKind.FillCooker:
                return Society.TryFindBucket(uid, tribe, here, out var bucket) ? bucket : null;

            case CFChoreKind.LoadCooker:
                if (social.Dish is not { } dish
                    || !_prototypes.TryIndex(dish, out var recipe)
                    || !TryComp(target, out CFFoodCookerComponent? cooker)
                    || Society.MissingTags((target, cooker), recipe) is not { } tags)
                    return null;

                if (Society.TryFindIngredient(uid, tribe, here, tags, out var ingredient))
                    return ingredient;

                if (Society.TryFindIngredientStore(tribe, here, tags, out var store))
                    social.Working = store;

                return null;

            case CFChoreKind.ServeDish:
                if (!TryComp(target, out CFFoodHolderComponent? holder))
                    return null;

                // Off the fire first, before it burns while a plate is fetched. The plate is the next round.
                if (Tribes.IsOnFire(tribe, target))
                    return null;

                if (holder.FoodData?.SliceProto != null)
                    return Society.TryFindKnife(uid, tribe, here, out var knife) ? knife : null;

                if (Society.TryFindDishware(uid, tribe, here, holder.FoodType, out var plate))
                    return plate;

                var type = holder.FoodType;
                if (Society.TryFindStoreWith(tribe, here, record => record.Dishware.TryGetValue(type, out var count) && count > 0, out var shelf))
                    social.Working = shelf;

                return null;
        }

        return null;
    }

    /// <summary>The water, until the bucket holds a soup's worth.</summary>
    private EntityUid? WaterDetour(CFErrand errand)
    {
        if (errand.Social.Tool is not { } bucket
            || !_solutions.TryGetDrainableSolution(bucket, out _, out var held)
            || held.Volume >= SoupWater)
            return null;

        var here = Xform.GetMapCoordinates(errand.Uid);
        EntityUid? nearest = null;
        var distance = float.MaxValue;
        foreach (var water in errand.Tribe.Comp.Waters)
        {
            if (TerminatingOrDeleted(water))
                continue;

            var length = (Xform.GetMapCoordinates(water).Position - here.Position).Length();
            if (length >= distance)
                continue;

            distance = length;
            nearest = water;
        }

        return nearest;
    }

    private void CookAtDetour(CFErrand errand, EntityUid detour)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        if (social.Chore == CFChoreKind.FillCooker)
        {
            if (social.Tool is not { } bucket
                || !_solutions.TryGetRefillableSolution(bucket, out var into, out var held)
                || !_solutions.TryGetDrainableSolution(detour, out var from, out _))
                return;

            var drawn = _solutions.Drain(detour, from.Value, FixedPoint2.Min(held.AvailableVolume, SoupWater));
            _solutions.TryAddSolution(into.Value, drawn);
            if (held.Volume < SoupWater)
                social.Errand = null;

            return;
        }

        social.Working = null;
        if (TryComp(detour, out StorageComponent? storage) && Errand(errand) is { } target)
        {
            foreach (var item in storage.Container.ContainedEntities)
            {
                if (!Wanted(errand, target, item) || !Hands.TryPickupAnyHand(uid, item))
                    continue;

                Tribes.NoteTaken(tribe, detour, item);
                social.Tool = item;
                Tribes.Claim(tribe, item, uid);
                return;
            }
        }

        // What the tribe thought was there is not: look again before trusting the store.
        Tribes.LookInto(tribe, detour);
        social.Errand = null;
    }

    private EntityUid? Errand(CFErrand errand)
    {
        return errand.Social.Errand;
    }

    /// <summary>Whether this, out of a store, is what the chore wants in hand.</summary>
    private bool Wanted(CFErrand errand, EntityUid target, EntityUid item)
    {
        var social = errand.Social;
        if (social.Chore == CFChoreKind.ServeDish)
        {
            return TryComp(target, out CFFoodHolderComponent? dish)
                   && TryComp(item, out CFFoodHolderComponent? plate)
                   && Tribes.IsDishware(item, plate)
                   && plate.FoodType == dish.FoodType;
        }

        return social.Dish is { } id
               && _prototypes.TryIndex(id, out var recipe)
               && TryComp(target, out CFFoodCookerComponent? cooker)
               && Society.MissingTags((target, cooker), recipe) is { } tags
               && Tribes.IsFood(item)
               && Society.HasAnyTag(item, tags);
    }

    private bool Cook(CFErrand errand, EntityUid target)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        if (!TryComp(target, out CFFoodCookerComponent? cooker))
            return true;

        switch (social.Chore)
        {
            case CFChoreKind.LoadCooker:
                if (social.Tool is { } ingredient
                    && Hands.IsHolding(uid, ingredient)
                    && Containers.TryGetContainer(target, cooker.ContainerId, out var container))
                {
                    Containers.Insert(ingredient, container);
                }

                return true;

            case CFChoreKind.FillCooker:
                if (social.Tool is not { } bucket
                    || !_solutions.TryGetDrainableSolution(bucket, out var from, out var held)
                    || !_solutions.TryGetSolution(target, cooker.SolutionId, out var pot, out var inPot))
                    return true;

                var poured = _solutions.Drain(bucket, from.Value, FixedPoint2.Min(FixedPoint2.Min(held.Volume, SoupWater), inPot.AvailableVolume));
                _solutions.TryAddSolution(pot.Value, poured);
                Hands.TryDrop(uid, bucket);
                return true;

            case CFChoreKind.HeatCooker:
                // Lit or not: the cook lights it next, now that there is something on it.
                EntityUid? fire = null;
                foreach (var hearth in tribe.Fires)
                {
                    if (TerminatingOrDeleted(hearth))
                        continue;

                    fire = hearth;
                    break;
                }

                if (fire == null)
                    return true;

                // Set down on the fire, where its heat reaches it.
                Xform.SetCoordinates(target, Transform(fire.Value).Coordinates);
                _physics.WakeBody(target);
                Tribes.Say(uid, Loc.GetString("cf-tribe-line-cook-on"));
                social.Cooker = null;
                social.Dish = null;
                return true;

            case CFChoreKind.ServeDish:
                return Serve(errand, target);
        }

        return true;
    }

    /// <summary>
    /// Takes the dish off the fire before it burns, then serves one plate or bowl of it, or cuts a pie. The plate stays
    /// in hand: putting a dish in a store is the next chore.
    /// </summary>
    private bool Serve(CFErrand errand, EntityUid target)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        if (!TryComp(target, out CFFoodHolderComponent? holder) || holder.FoodData == null)
            return true;

        if (Tribes.IsOnFire(tribe, target))
        {
            if (!Tribes.TryServingSpot(tribe, uid, out var spot))
                return true;

            Xform.SetCoordinates(target, spot);
            _physics.WakeBody(target);
            Tribes.Say(uid, Loc.GetString("cf-tribe-line-cook-done"));
        }

        if (holder.FoodData.SliceProto != null)
        {
            if (social.Tool is not { } knife || !Hands.IsHolding(uid, knife))
                return true;

            if (Timing.CurTime < (social.ArrivedAt ?? Timing.CurTime) + CutTime)
                return false;

            _cooker.Cut((target, holder));
            Hands.TryDrop(uid, knife);
            return true;
        }

        if (social.Tool is not { } plate
            || !Hands.IsHolding(uid, plate)
            || !TryComp(plate, out CFFoodHolderComponent? dish))
            return true;

        _cooker.TryTransferFood((plate, dish), (target, holder));
        return true;
    }
}
