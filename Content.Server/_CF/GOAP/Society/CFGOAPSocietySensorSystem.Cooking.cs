using Content.Shared.CF.Cooking;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>
/// The cook's part of the chores. It picks a dish the stores have the ingredients for, of the kind they hold fewest
/// of, loads a pot, pan or pie plate with it one ingredient at a time (water first for a soup, so the pot never
/// starts on a mess), sets it on the fire, and when the dish is done takes it off and serves it into plates and
/// bowls, or cuts a pie. The cooker picks its own recipe from what is in it, as it does for a player.
/// </summary>
public sealed partial class CFGOAPSocietySensorSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;

    private static readonly CFFoodType[] FoodTypes = { CFFoodType.Meal, CFFoodType.Soup, CFFoodType.Pie };

    /// <summary>The cook's next step with a dish, if it has one to take.</summary>
    public bool TryFindCookChore(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, CFGOAPSocialComponent social, out EntityUid chore, out CFChoreKind kind)
    {
        chore = default;
        kind = CFChoreKind.None;

        // A dish done comes first, before it burns.
        foreach (var cooker in tribe.Cookers)
        {
            if (TerminatingOrDeleted(cooker) || !TryComp(cooker, out CFFoodHolderComponent? holder) || holder.FoodData == null)
                continue;

            if (!_tribes.IsFree(tribe, cooker, uid))
                continue;

            // Off the fire it waits until there is a plate or a knife for it.
            if (!_tribes.IsOnFire(tribe, cooker) && !CanServe(uid, tribe, here, cooker, holder))
                continue;

            chore = cooker;
            kind = CFChoreKind.ServeDish;
            return true;
        }

        // A dish is loaded before the fire is lit, so no wood burns while the cook fetches ingredients.
        if (tribe.Fires.Count == 0)
            return false;

        // A plan whose cooker went, was moved onto the fire, or was filled by somebody else is dropped.
        if (social.Cooker is { } planned
            && (TerminatingOrDeleted(planned)
                || _containers.IsEntityInContainer(planned)
                || social.Dish is not { } dish
                || !_prototypes.TryIndex(dish, out _)
                || _tribes.IsOnFire(tribe, planned)
                || TryComp(planned, out CFFoodHolderComponent? full) && full.FoodData != null))
        {
            social.Cooker = null;
            social.Dish = null;
        }

        // A cooker somebody loaded and left (the cook died, changed job, or ran out of an ingredient) goes on the fire
        // as it is, rather than standing loaded for good: the cooker makes what its contents fit.
        if (social.Cooker == null && TryFindAbandonedCooker(uid, tribe, out var abandoned))
        {
            chore = abandoned;
            kind = CFChoreKind.HeatCooker;
            return true;
        }

        if (social.Cooker == null && !TryPlanDish(uid, tribe, social))
            return false;

        var target = social.Cooker!.Value;
        var recipe = _prototypes.Index(social.Dish!.Value);
        if (!TryComp(target, out CFFoodCookerComponent? cookerComp))
            return false;

        switch (NextNeed(uid, tribe, here, (target, cookerComp), recipe))
        {
            case CFCookNeed.Water:
                chore = target;
                kind = CFChoreKind.FillCooker;
                return true;
            case CFCookNeed.Ingredient:
                chore = target;
                kind = CFChoreKind.LoadCooker;
                return true;
            case CFCookNeed.Heat:
                chore = target;
                kind = CFChoreKind.HeatCooker;
                return true;
            default:
                // It cannot get what is missing after all. What is in it already is cooked as it is.
                social.Cooker = null;
                social.Dish = null;
                if (!HasIngredients(target))
                    return false;

                chore = target;
                kind = CFChoreKind.HeatCooker;
                return true;
        }
    }

    /// <summary>Whether a loaded cooker stands on the fire and is not done, so the fire is worth feeding.</summary>
    public bool IsCooking(CFGOAPTribeComponent tribe)
    {
        foreach (var cooker in tribe.Cookers)
        {
            if (TerminatingOrDeleted(cooker) || !_tribes.IsOnFire(tribe, cooker))
                continue;

            if (TryComp(cooker, out CFFoodHolderComponent? holder) && holder.FoodData == null && HasIngredients(cooker))
                return true;
        }

        return false;
    }

    /// <summary>A loaded cooker off the fire that no member is loading.</summary>
    private bool TryFindAbandonedCooker(EntityUid uid, CFGOAPTribeComponent tribe, out EntityUid cooker)
    {
        foreach (var candidate in tribe.Cookers)
        {
            if (TerminatingOrDeleted(candidate)
                || _containers.IsEntityInContainer(candidate)
                || _tribes.IsOnFire(tribe, candidate)
                || !HasIngredients(candidate)
                || !TryComp(candidate, out CFFoodHolderComponent? holder)
                || holder.FoodData != null
                || IsBeingLoaded(uid, candidate))
                continue;

            cooker = candidate;
            return true;
        }

        cooker = default;
        return false;
    }

    private bool IsBeingLoaded(EntityUid self, EntityUid cooker)
    {
        var query = EntityQueryEnumerator<CFGOAPSocialComponent>();
        while (query.MoveNext(out var member, out var social))
        {
            if (member != self && social.Cooker == cooker && _mobState.IsAlive(member))
                return true;
        }

        return false;
    }

    private bool HasIngredients(EntityUid cooker)
    {
        return TryComp(cooker, out CFFoodCookerComponent? comp)
               && _containers.TryGetContainer(cooker, comp.ContainerId, out var container)
               && container.ContainedEntities.Count > 0;
    }

    /// <summary>
    /// Picks the dish to make: of the food type the stores hold fewest of, with an empty cooker of that type to hand,
    /// the hardest recipe whose every ingredient tag the stores hold and whose water the tribe can fetch. A recipe
    /// that only takes leftovers is never chosen. With <paramref name="social"/> null it only says whether there is one.
    /// </summary>
    public bool TryPlanDish(EntityUid uid, CFGOAPTribeComponent tribe, CFGOAPSocialComponent? social)
    {
        CFCookingRecipePrototype? best = null;
        EntityUid bestCooker = default;
        var bestDishes = int.MaxValue;
        var bestComplexity = float.MinValue;
        foreach (var type in FoodTypes)
        {
            if (!TryFindIdleCooker(tribe, type, out var cooker))
                continue;

            var dishes = _tribes.StoredDishes(tribe, type);
            foreach (var recipe in _prototypes.EnumeratePrototypes<CFCookingRecipePrototype>())
            {
                if (recipe.FoodType != type || !CanMake(uid, tribe, recipe))
                    continue;

                var complexity = recipe.Complexity();
                if (dishes > bestDishes || dishes == bestDishes && complexity <= bestComplexity)
                    continue;

                best = recipe;
                bestCooker = cooker;
                bestDishes = dishes;
                bestComplexity = complexity;
            }
        }

        if (best == null)
            return false;

        if (social != null)
        {
            social.Cooker = bestCooker;
            social.Dish = best.ID;
        }

        return true;
    }

    /// <summary>An empty cooker of this type that is not on the fire and nobody else is loading.</summary>
    private bool TryFindIdleCooker(CFGOAPTribeComponent tribe, CFFoodType type, out EntityUid cooker)
    {
        foreach (var candidate in tribe.Cookers)
        {
            if (TerminatingOrDeleted(candidate)
                || _containers.IsEntityInContainer(candidate)
                || !TryComp(candidate, out CFFoodCookerComponent? comp)
                || comp.FoodType != type
                || !TryComp(candidate, out CFFoodHolderComponent? holder)
                || holder.FoodData != null
                || HasIngredients(candidate)
                || _tribes.IsOnFire(tribe, candidate))
                continue;

            cooker = candidate;
            return true;
        }

        cooker = default;
        return false;
    }

    /// <summary>Whether the stores hold an ingredient for each of its tags, and the tribe can fetch its water.</summary>
    private bool CanMake(EntityUid uid, CFGOAPTribeComponent tribe, CFCookingRecipePrototype recipe)
    {
        var asks = false;
        foreach (var requirement in recipe.Requirements)
        {
            switch (requirement)
            {
                case CFTagRequired tags:
                    asks = true;
                    if (!StoresHoldAny(tribe, tags.Tags))
                        return false;
                    break;
                case CFReagentRequired:
                    if (tribe.Waters.Count == 0 || !TryFindBucket(uid, tribe, _transform.GetMapCoordinates(uid), out _))
                        return false;
                    break;
                case CFTagBlocked:
                    break;
                default:
                    // Leftovers, or a requirement the cook does not know how to meet.
                    return false;
            }
        }

        return asks;
    }

    private bool StoresHoldAny(CFGOAPTribeComponent tribe, List<ProtoId<TagPrototype>> tags)
    {
        foreach (var tag in tags)
        {
            if (_tribes.StoredTag(tribe, tag.Id) > 0)
                return true;
        }

        return false;
    }

    private enum CFCookNeed
    {
        Stuck,
        Water,
        Ingredient,
        Heat,
    }

    /// <summary>What the cooker needs next for the dish: water first, then each ingredient, then the fire.</summary>
    private CFCookNeed NextNeed(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, Entity<CFFoodCookerComponent> cooker, CFCookingRecipePrototype recipe)
    {
        var placed = PlacedTags(cooker);
        _solutions.TryGetSolution(cooker.Owner, cooker.Comp.SolutionId, out _, out var solution);
        foreach (var requirement in recipe.Requirements)
        {
            if (requirement is CFReagentRequired && !requirement.IsMet(placed, solution))
                return TryFindBucket(uid, tribe, here, out _) && tribe.Waters.Count > 0 ? CFCookNeed.Water : CFCookNeed.Stuck;
        }

        foreach (var requirement in recipe.Requirements)
        {
            if (requirement is CFTagRequired tags && !requirement.IsMet(placed, solution))
                return HasIngredientFor(uid, tribe, here, tags.Tags) ? CFCookNeed.Ingredient : CFCookNeed.Stuck;
        }

        return CFCookNeed.Heat;
    }

    /// <summary>The tags of everything in the cooker, as the cooker reads them.</summary>
    public List<ProtoId<TagPrototype>> PlacedTags(Entity<CFFoodCookerComponent> cooker)
    {
        var tags = new List<ProtoId<TagPrototype>>();
        if (!_containers.TryGetContainer(cooker, cooker.Comp.ContainerId, out var container))
            return tags;

        foreach (var contained in container.ContainedEntities)
        {
            if (TryComp(contained, out TagComponent? tag))
                tags.AddRange(tag.Tags);
        }

        return tags;
    }

    /// <summary>The first tag requirement of the dish the cooker does not meet yet.</summary>
    public List<ProtoId<TagPrototype>>? MissingTags(Entity<CFFoodCookerComponent> cooker, CFCookingRecipePrototype recipe)
    {
        var placed = PlacedTags(cooker);
        foreach (var requirement in recipe.Requirements)
        {
            if (requirement is CFTagRequired tags && !requirement.IsMet(placed, null))
                return tags.Tags;
        }

        return null;
    }

    private bool HasIngredientFor(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, List<ProtoId<TagPrototype>> tags)
    {
        return TryFindIngredient(uid, tribe, here, tags, out _) || StoresHoldAny(tribe, tags);
    }

    /// <summary>Something with one of these tags, in hand or lying in sight with a hand free for it.</summary>
    public bool TryFindIngredient(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, List<ProtoId<TagPrototype>> tags, out EntityUid item)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!HasAnyTag(held, tags))
                continue;

            item = held;
            return true;
        }

        item = default;
        return _hands.CountFreeHands(uid) > 0
               && TryFindLoose<TagComponent>(uid, tribe, here, candidate => _tribes.IsFood(candidate) && !_tribes.IsDish(candidate) && HasAnyTag(candidate, tags), out item, out _);
    }

    public bool HasAnyTag(EntityUid uid, List<ProtoId<TagPrototype>> tags)
    {
        return _tags.HasAnyTag(uid, tags);
    }

    /// <summary>A store the tribe knows holds something with one of these tags.</summary>
    public bool TryFindIngredientStore(CFGOAPTribeComponent tribe, MapCoordinates here, List<ProtoId<TagPrototype>> tags, out EntityUid store)
    {
        return TryFindStoreWith(tribe, here, record =>
        {
            foreach (var tag in tags)
            {
                if (record.Tags.TryGetValue(tag.Id, out var count) && count > 0)
                    return true;
            }

            return false;
        }, out store);
    }

    /// <summary>A plate or bowl for this dish, or a knife for a pie: in hand, lying in sight, or in a store.</summary>
    private bool CanServe(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, EntityUid cooker, CFFoodHolderComponent holder)
    {
        if (holder.FoodData?.SliceProto != null)
            return TryFindKnife(uid, tribe, here, out _);

        return TryFindDishware(uid, tribe, here, holder.FoodType, out _)
               || TryFindStoreWith(tribe, here, record => record.Dishware.TryGetValue(holder.FoodType, out var count) && count > 0, out _);
    }

    /// <summary>An empty plate or bowl that takes this dish, in hand or lying in sight.</summary>
    public bool TryFindDishware(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, CFFoodType type, out EntityUid dishware)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!TryComp(held, out CFFoodHolderComponent? holder) || !_tribes.IsDishware(held, holder) || holder.FoodType != type)
                continue;

            dishware = held;
            return true;
        }

        dishware = default;
        return _hands.CountFreeHands(uid) > 0
               && TryFindLoose<CFFoodHolderComponent>(uid, tribe, here,
                   candidate => TryComp(candidate, out CFFoodHolderComponent? holder) && _tribes.IsDishware(candidate, holder) && holder.FoodType == type,
                   out dishware, out _);
    }

    /// <summary>A knife in hand, or one of the tribe's lying about.</summary>
    public bool TryFindKnife(EntityUid uid, CFGOAPTribeComponent tribe, MapCoordinates here, out EntityUid knife)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!tribe.Knives.Contains(held) && !_tribes.IsKnife(held))
                continue;

            knife = held;
            return true;
        }

        knife = default;
        if (_hands.CountFreeHands(uid) == 0)
            return false;

        foreach (var candidate in tribe.Knives)
        {
            if (TerminatingOrDeleted(candidate) || _containers.IsEntityInContainer(candidate) || !_tribes.IsFree(tribe, candidate, uid))
                continue;

            knife = candidate;
            return true;
        }

        return false;
    }
}
