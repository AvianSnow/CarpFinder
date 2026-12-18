using Content.Server.CF.GOAP.Encounters;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.Farming;
using Content.Shared.Nutrition.Components;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>
/// A tribe that eats well grows. When the community chest holds <see cref="CFGOAPTribeComponent.GrowAt"/> meals a
/// cook made, <see cref="CFGOAPTribeComponent.GrowCost"/> of them are eaten up and a hatchling appears beside the
/// chest, joins the group, and is given a job by the leader there and then.
/// </summary>
public sealed partial class CFGOAPTribeSystem
{
    [Dependency] private Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem _growthSolutions = default!;

    /// <summary>Raw produce and raw meat are ingredients, not meals, however they could be eaten.</summary>
    private static readonly ProtoId<TagPrototype>[] Unprepared = { "CFFarmFood", "CFVegetable", "CFFruits", "Fruit", "Raw" };

    /// <summary>Something a cook made: a served dish, a pie piece, a loaf or its slices, cooked meat.</summary>
    public bool IsPrepared(EntityUid uid)
    {
        if (TryComp(uid, out Content.Shared.CF.Cooking.CFFoodHolderComponent? holder))
            return IsDish(uid, holder);

        var stage = Stage(uid);
        return stage is CFFoodStage.Ready or CFFoodStage.Slice
               && !HasComp<CFSeedComponent>(uid)
               && !_tags.HasAnyTag(uid, Unprepared);
    }

    private void UpkeepGrowth(Entity<CFGOAPTribeComponent> ent, List<EntityUid> members)
    {
        var tribe = ent.Comp;
        if (_timing.CurTime < tribe.NextGrow
            || members.Count >= tribe.MaxMembers
            || tribe.Chest is not { } chest
            || TerminatingOrDeleted(chest)
            || !tribe.Stock.TryGetValue(chest, out var record)
            || record.Prepared < tribe.GrowAt
            || !TryComp(chest, out StorageComponent? storage)
            || !TryComp(ent, out CFGOAPEncounterSpawnerComponent? group))
            return;

        tribe.NextGrow = _timing.CurTime + tribe.GrowEvery;

        // Count what is really there before anything goes: the tribe's tally may be out of date.
        var meals = new List<EntityUid>();
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (IsPrepared(item))
                meals.Add(item);
        }

        if (meals.Count < tribe.GrowCost)
        {
            LookInto(tribe, chest);
            return;
        }

        // A meal on a plate or in a bowl is eaten off it: the plate stays, empty, for the cook to serve into again.
        for (var i = 0; i < tribe.GrowCost; i++)
        {
            var meal = meals[i];
            // Emptying it is what stock eating does: the cooker system forgets the dish when its solution runs dry.
            if (HasComp<CFFoodHolderComponent>(meal) && TryComp(meal, out EdibleComponent? edible)
                && _growthSolutions.TryGetSolution(meal, edible.Solution, out var food, out _))
            {
                _growthSolutions.RemoveAllSolution(food.Value);
                continue;
            }

            // Deleted at once, so the count below does not see it.
            Del(meal);
        }

        LookInto(tribe, chest);

        var newborn = SpawnAtPosition(tribe.Newborn, Transform(chest).Coordinates);
        EntityManager.System<CFGOAPEncounterSystem>().Enlist((ent.Owner, group), newborn);
        Join(ent, newborn, group.Members.Count - 1);

        if (tribe.Leader is { } leader)
            Say(leader, Loc.GetString("cf-tribe-line-born", ("name", Comp<CFGOAPSocialComponent>(newborn).Name)));

        // The leader gives it the job the tribe lacks most, then and there.
        var social = Comp<CFGOAPSocialComponent>(newborn);
        Promise(ent, newborn, CFTribeJobs.Pick(Held(ent), IngredientsLow(ent)));
        Tell(ent, newborn, social);
        RefreshLists(ent);
    }
}
