using System.Numerics;
using Content.Shared.CF.Cooking;
using Content.Shared.Item;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>
/// What the tribe knows about its kitchen: plates and bowls, served dishes, the tags its stored ingredients carry, and
/// whether a pot, pan or pie plate stands on the fire.
/// </summary>
public sealed partial class CFGOAPTribeSystem
{
    /// <summary>How close to a fire a cooker has to stand to be on it.</summary>
    private const float OnFireRange = 0.75f;

    /// <summary>A plate, bowl or other holder with a dish served in it. A cooker is not a dish until it is served.</summary>
    public bool IsDish(EntityUid uid, CFFoodHolderComponent? holder = null)
    {
        return Resolve(uid, ref holder, false)
               && holder.CanAcceptFood
               && holder.FoodData != null
               && HasComp<ItemComponent>(uid)
               && !HasComp<CFFoodCookerComponent>(uid);
    }

    /// <summary>An empty plate or bowl, waiting for a dish.</summary>
    public bool IsDishware(EntityUid uid, CFFoodHolderComponent? holder = null)
    {
        return Resolve(uid, ref holder, false)
               && holder.CanAcceptFood
               && holder.FoodData == null
               && HasComp<ItemComponent>(uid)
               && !HasComp<CFFoodCookerComponent>(uid);
    }

    /// <summary>Something that slices: a kitchen knife, a survival knife.</summary>
    public bool IsKnife(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid)
               && TryComp(uid, out Content.Shared.Tools.Components.ToolComponent? tool)
               && _tools.HasQuality(uid, Slicing.Id, tool);
    }

    /// <summary>Whether this pot, pan or pie plate stands on a fire the tribe has, lit or not.</summary>
    public bool IsOnFire(CFGOAPTribeComponent tribe, EntityUid cooker)
    {
        return IsOnFire(tribe, _transform.GetMapCoordinates(cooker));
    }

    private bool IsOnFire(CFGOAPTribeComponent tribe, MapCoordinates at)
    {
        foreach (var fire in tribe.Fires)
        {
            if (TerminatingOrDeleted(fire))
                continue;

            var fireAt = _transform.GetMapCoordinates(fire);
            if (fireAt.MapId == at.MapId && (fireAt.Position - at.Position).Length() <= OnFireRange)
                return true;
        }

        return false;
    }

    /// <summary>A cook close enough to stand in the hearth must put the pan beside it to fetch a plate.</summary>
    public bool TryServingSpot(CFGOAPTribeComponent tribe, EntityUid cook, out EntityCoordinates spot)
    {
        var here = _transform.GetMoverCoordinates(cook);
        spot = here;
        if (!IsOnFire(tribe, _transform.ToMapCoordinates(here)))
            return true;

        ReadOnlySpan<Vector2> sides = [Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY];
        foreach (var side in sides)
        {
            var candidate = here.Offset(side);
            var at = _transform.ToMapCoordinates(candidate);
            if (IsOnFire(tribe, at) || !_steering.IsWalkable(cook, at))
                continue;

            spot = candidate;
            return true;
        }

        return false;
    }

    /// <summary>The tags a cooking recipe could ask for, of everything the stores hold.</summary>
    public int StoredTag(CFGOAPTribeComponent tribe, string tag)
    {
        var count = 0;
        foreach (var store in tribe.Stores)
        {
            if (tribe.Stock.TryGetValue(store, out var record) && record.Tags.TryGetValue(tag, out var some))
                count += some;
        }

        return count;
    }

    /// <summary>Served dishes of this kind in the stores.</summary>
    public int StoredDishes(CFGOAPTribeComponent tribe, CFFoodType type)
    {
        var count = 0;
        foreach (var store in tribe.Stores)
        {
            if (tribe.Stock.TryGetValue(store, out var record) && record.Dishes.TryGetValue(type, out var some))
                count += some;
        }

        return count;
    }

    private void CountKitchen(CFStoreRecord record, EntityUid item, int by)
    {
        if (TryComp(item, out CFFoodHolderComponent? holder) && !HasComp<CFFoodCookerComponent>(item))
        {
            if (IsDishware(item, holder))
            {
                Add(record.Dishware, holder.FoodType, by);
            }
            else if (IsDish(item, holder))
            {
                Add(record.Dishes, holder.FoodType, by);
                record.Prepared = Math.Max(0, record.Prepared + by);
            }

            return;
        }

        if (IsPrepared(item))
            record.Prepared = Math.Max(0, record.Prepared + by);

        if (!IsFood(item) || !TryComp(item, out TagComponent? tags))
            return;

        foreach (var tag in tags.Tags)
        {
            Add(record.Tags, tag.Id, by);
        }
    }

    private static void Add<T>(Dictionary<T, int> counts, T key, int by) where T : notnull
    {
        counts.TryGetValue(key, out var count);
        count = Math.Max(0, count + by);
        if (count == 0)
            counts.Remove(key);
        else
            counts[key] = count;
    }
}
