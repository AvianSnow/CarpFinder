using System.Numerics;
using Content.Server.CF.Temperature;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Farming;
using Content.Shared.CF.GOAP;
using Content.Shared.Fluids.Components;
using Content.Shared.Item;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Society.Steps;

/// <summary>
/// Keeps the nest: the fire is fed and relit, rubbish is picked up and thrown out past the nest's edge, a puddle is
/// wiped up, and a coin, a potion, fuel or anything in its own hand that nobody can use goes into a store. The
/// tribe's count of what each store holds follows, so nobody opens a crate to find out.
/// </summary>
public sealed partial class CFGOAPKeepNestStepSystem : CFGOAPErrandStepSystem
{
    private static readonly EntProtoId Sparkle = "PuddleSparkle";

    /// <summary>How far past the nest's edge rubbish is thrown, in tiles.</summary>
    private const float ThrowBeyond = 3f;

    private const float ThrowSpeed = 8f;

    private static readonly TimeSpan WipeTime = TimeSpan.FromSeconds(2);

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private CFFireplaceSystem _fireplaces = default!;
    [Dependency] private CFObjectBreakSystem _breaks = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.KeepNest;

    protected override float Reach => 1.4f;

    protected override TimeSpan Dwell => TimeSpan.FromSeconds(0.5);

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        var found = Society.TryFindChore(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), out target, out var kind);
        errand.Social.Chore = found ? kind : CFChoreKind.None;
        return found;
    }

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (TryGetErrand(ent, out var before))
        {
            before.Social.Working = null;
            before.Social.Chore = CFChoreKind.None;
        }

        base.Begin(ent, action);

        // The fire serves everyone at once.
        if (TryGetErrand(ent, out var errand) && errand.Social.Chore == CFChoreKind.FeedFire && errand.Social.Errand is { } fire)
            Tribes.Release(errand.Tribe.Comp, fire, ent);
    }

    /// <summary>
    /// Feeding the fire wants fuel in hand: a piece in its hand or lying about, or one out of a store. Felling a tree
    /// wants a hatchet.
    /// </summary>
    protected override EntityUid? PickTool(CFErrand errand, EntityUid target)
    {
        if (errand.Social.Chore == CFChoreKind.FetchWood && !HasComp<ItemComponent>(target))
            return Society.TryFindHatchet(errand.Uid, errand.Tribe.Comp, Xform.GetMapCoordinates(errand.Uid), out var hatchet) ? hatchet : null;

        switch (errand.Social.Chore)
        {
            case CFChoreKind.LoadCooker:
            case CFChoreKind.FillCooker:
            case CFChoreKind.ServeDish:
                return CookTool(errand, target);
            case CFChoreKind.FeedFire:
                break;
            default:
                return null;
        }

        var here = Xform.GetMapCoordinates(errand.Uid);
        if (Society.TryFindFuel(errand.Uid, errand.Tribe.Comp, here, out var fuel))
            return fuel;

        if (Society.TryFindStoreWith(errand.Tribe.Comp, here, record => record.Fuel > 0, out var store))
            errand.Social.Working = store;

        return null;
    }

    protected override EntityUid? Detour(CFErrand errand, EntityUid target)
    {
        // The store the fuel, ingredient or plate is in, until it is in hand. The water, until the bucket holds enough.
        var social = errand.Social;
        if (social.Chore == CFChoreKind.FillCooker)
            return WaterDetour(errand);

        return social.Chore is CFChoreKind.FeedFire or CFChoreKind.LoadCooker or CFChoreKind.ServeDish
               && social.Tool == null && social.Working is { } store ? store : null;
    }

    protected override void AtDetour(CFErrand errand, EntityUid detour)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        if (social.Chore is CFChoreKind.LoadCooker or CFChoreKind.FillCooker or CFChoreKind.ServeDish)
        {
            CookAtDetour(errand, detour);
            return;
        }

        social.Working = null;
        if (TryComp(detour, out StorageComponent? storage))
        {
            foreach (var item in storage.Container.ContainedEntities)
            {
                if (!Tribes.IsFirewood(item) || !Hands.TryPickupAnyHand(uid, item))
                    continue;

                Tribes.NoteTaken(tribe, detour, item);
                social.Tool = item;
                Tribes.Claim(tribe, item, uid);
                return;
            }
        }

        // The tribe thought there was fuel here. Now it knows better.
        if (tribe.Stock.TryGetValue(detour, out var record))
            record.Fuel = 0;

        social.Errand = null;
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe.Comp;
        switch (social.Chore)
        {
            case CFChoreKind.FeedFire:
                if (social.Tool is not { } fuel || !Hands.IsHolding(uid, fuel) || !TryComp(target, out CFFireplaceComponent? fireplace))
                    return true;

                // One piece off a stack. What is left stays in hand, and goes to a store as the next chore.
                var piece = fuel;
                if (TryComp(fuel, out StackComponent? stack) && stack.Count > 1 && _stacks.Split((fuel, stack), 1, Xform.GetMoverCoordinates(uid), uid) is { } split)
                    piece = split;

                _fireplaces.TryFeed((target, fireplace), piece, uid);
                return true;

            case CFChoreKind.Puddle:
                if (Timing.CurTime < (social.ArrivedAt ?? Timing.CurTime) + WipeTime)
                    return false;

                if (HasComp<PuddleComponent>(target))
                {
                    SpawnAttachedTo(Sparkle, Transform(target).Coordinates);
                    QueueDel(target);
                }

                return true;

            case CFChoreKind.Rubbish:
                if (!Hands.IsHolding(uid, target) && (Containers.IsEntityInContainer(target) || !Hands.TryPickupAnyHand(uid, target)))
                    return true;

                ThrowOut(errand, target);
                return true;

            case CFChoreKind.Valuable:
                // At the store, with the thing in hand.
                if (HasComp<StorageComponent>(target))
                {
                    if (social.Working is { } item && Hands.IsHolding(uid, item) && _storage.Insert(target, item, out _, user: uid))
                        Tribes.NoteStored(tribe, target, item);

                    return true;
                }

                if (!Hands.IsHolding(uid, target) && (Containers.IsEntityInContainer(target) || !Hands.TryPickupAnyHand(uid, target)))
                    return true;

                if (!Tribes.TryFindStore(tribe, target, Xform.GetMapCoordinates(uid), out var store, uid))
                {
                    // Nowhere to keep it, not even its own pack. Down it goes, so its hands are free.
                    Hands.TryDrop(uid, target);
                    return true;
                }

                // Its own pack is right here: stash it and be done.
                if (Tribes.TryGetPack(uid, out var pack) && store == pack)
                {
                    if (_storage.Insert(pack, target, out _, user: uid))
                        Tribes.NoteStored(tribe, pack, target);

                    return true;
                }

                // Now the errand is to the store. Run walks there and calls this again.
                Tribes.Release(tribe, target, uid);
                social.Working = target;
                social.Errand = store;
                social.ArrivedAt = null;
                social.WalkTarget = null;
                return false;

            case CFChoreKind.Report:
                Report(errand);
                return true;

            case CFChoreKind.TellOrder:
                if (Tribes.OrderToTell(errand.Tribe, out var worker) is { } order && worker == target)
                    Tribes.TellOrder(order, uid, target);

                return true;

            case CFChoreKind.FetchDirt:
            case CFChoreKind.FetchWood:
                // Something lying loose is picked up, and goes to a store as the next chore.
                if (HasComp<ItemComponent>(target))
                {
                    if (!Containers.IsEntityInContainer(target))
                        Hands.TryPickupAnyHand(uid, target);

                    return true;
                }

                // An earth wall is dug, or a tree felled, by hand: what it drops is picked up next.
                if (Timing.CurTime < (social.ArrivedAt ?? Timing.CurTime) + tribe.DigTime)
                    return false;

                if (social.Chore == CFChoreKind.FetchWood && (social.Tool is not { } axe || !Hands.IsHolding(uid, axe)))
                    return true;

                _breaks.Break(uid, target);
                if (social.Tool is { } tool && Hands.IsHolding(uid, tool))
                    Hands.TryDrop(uid, tool);

                return true;

            case CFChoreKind.BuildSeedbed:
                return Build(errand, target);

            case CFChoreKind.LoadCooker:
            case CFChoreKind.FillCooker:
            case CFChoreKind.HeatCooker:
            case CFChoreKind.ServeDish:
                return Cook(errand, target);

            default:
                return true;
        }
    }

    /// <summary>
    /// At the leader: a worker says its order is done, or a farmer asks for farmland. The farmer's ask becomes an order
    /// for dirt, or straight for a seedbed when the stores already hold the planks and dirt for one.
    /// </summary>
    private void Report(CFErrand errand)
    {
        var uid = errand.Uid;
        var tribe = errand.Tribe;
        foreach (var order in tribe.Comp.Orders)
        {
            if (order.State != CFWorkOrderState.Told || order.Worker != uid || !Society.OrderDone(tribe.Comp, order))
                continue;

            Tribes.FinishOrder(tribe, order, uid);
            return;
        }

        if (!Society.NeedsFarmland(uid, tribe, Xform.GetMapCoordinates(uid)))
            return;

        Tribes.Say(uid, Loc.GetString("cf-tribe-line-need-soil"));
        var ready = Society.TryFindStoreWith(tribe.Comp, Xform.GetMapCoordinates(uid), record => record.Planks >= 2 && record.Dirt >= 1, out _);
        Tribes.PostOrder(tribe.Comp, ready ? CFWorkOrderKind.BuildSeedbed : CFWorkOrderKind.FetchDirt, uid);
    }

    /// <summary>
    /// The builder's two stops: at a store it takes two planks and a dirt block, and by a seedbed (or the fire) it works
    /// a while and a new seedbed stands on a free tile beside it.
    /// </summary>
    private bool Build(CFErrand errand, EntityUid target)
    {
        var uid = errand.Uid;
        var social = errand.Social;
        var tribe = errand.Tribe;
        if (!social.HasBedMaterials)
        {
            social.HasBedMaterials = TakeBedMaterials(tribe.Comp, target);
            return true;
        }

        if (Timing.CurTime < (social.ArrivedAt ?? Timing.CurTime) + tribe.Comp.BuildTime)
            return false;

        // Beside the bed it stopped at, else beside any other bed, else round the fire.
        if (!TryFindBedTile(uid, target, out var tile) && !TryFindAnyBedTile(errand, target, out tile))
            return true;

        SpawnAtPosition(tribe.Comp.Seedbed, tile);
        social.HasBedMaterials = false;
        var built = tribe.Comp.Orders.Find(order => order.Kind == CFWorkOrderKind.BuildSeedbed && order.Worker == uid && order.State == CFWorkOrderState.Told);
        if (built != null)
        {
            Tribes.Say(uid, Loc.GetString("cf-tribe-line-done-buildseedbed"));
            tribe.Comp.Orders.Remove(built);
        }

        Tribes.Survey(tribe);
        return true;
    }

    private bool TryFindAnyBedTile(CFErrand errand, EntityUid tried, out EntityCoordinates tile)
    {
        var tribe = errand.Tribe.Comp;
        foreach (var bed in tribe.Plots)
        {
            if (bed != tried && !TerminatingOrDeleted(bed) && TryFindBedTile(errand.Uid, bed, out tile))
                return true;
        }

        foreach (var fire in tribe.Fires)
        {
            if (fire != tried && !TerminatingOrDeleted(fire) && TryFindBedTile(errand.Uid, fire, out tile))
                return true;
        }

        tile = default;
        return false;
    }

    /// <summary>Takes two planks and a dirt block out of the store. False, and nothing taken, when it does not hold them.</summary>
    private bool TakeBedMaterials(CFGOAPTribeComponent tribe, EntityUid store)
    {
        if (!TryComp(store, out StorageComponent? storage))
            return false;

        EntityUid? planks = null;
        EntityUid? dirt = null;
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (planks == null && Tribes.IsPlank(item) && Tribes.StackCount(item) >= 2)
                planks = item;
            else if (dirt == null && Tribes.IsDirt(item))
                dirt = item;
        }

        if (planks is not { } wood || dirt is not { } soil)
        {
            Tribes.LookInto(tribe, store);
            return false;
        }

        UseUp(wood, 2);
        UseUp(soil, 1);
        if (tribe.Stock.TryGetValue(store, out var record))
        {
            record.Planks = Math.Max(0, record.Planks - 2);
            record.Dirt = Math.Max(0, record.Dirt - 1);
        }

        return true;
    }

    private void UseUp(EntityUid item, int amount)
    {
        if (TryComp(item, out StackComponent? stack) && stack.Count > amount)
            _stacks.SetCount((item, stack), stack.Count - amount);
        else
            QueueDel(item);
    }

    /// <summary>
    /// A free tile for a new seedbed: beside the bed it stopped at, the nearest of the four to the builder; or two or
    /// three tiles out from the fire when there is no bed yet. Free is floor with nothing anchored on it, safe to stand on.
    /// </summary>
    private bool TryFindBedTile(EntityUid uid, EntityUid beside, out EntityCoordinates tile)
    {
        tile = default;
        var xform = Transform(beside);
        if (xform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return false;

        var centre = _maps.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        var here = Xform.GetWorldPosition(uid);
        var rings = HasComp<CFSoilComponent>(beside) ? new[] { 1 } : new[] { 2, 3 };
        var nearest = float.MaxValue;
        foreach (var ring in rings)
        {
            for (var x = -ring; x <= ring; x++)
            {
                for (var y = -ring; y <= ring; y++)
                {
                    // Beside a bed only the four sides; round the fire the whole ring.
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring || ring == 1 && x != 0 && y != 0)
                        continue;

                    var index = centre + new Vector2i(x, y);
                    if (!_maps.TryGetTileRef(grid, gridComp, index, out var tileRef) || tileRef.Tile.IsEmpty)
                        continue;

                    var anchored = _maps.GetAnchoredEntities(grid, gridComp, index);
                    if (anchored.MoveNext(out _))
                        continue;

                    var at = _maps.GridTileToLocal(grid, gridComp, index);
                    var world = Xform.ToMapCoordinates(at);
                    if (!Steering.IsWalkable(uid, world))
                        continue;

                    var distance = (world.Position - here).Length();
                    if (distance >= nearest)
                        continue;

                    nearest = distance;
                    tile = at;
                }
            }

            if (nearest < float.MaxValue)
                return true;
        }

        return false;
    }

    /// <summary>Throws it out of the nest, straight away from the fire. Past the nest's edge it is no longer a mess.</summary>
    private void ThrowOut(CFErrand errand, EntityUid rubbish)
    {
        var uid = errand.Uid;
        var tribe = errand.Tribe.Comp;
        var here = Xform.GetMapCoordinates(uid);
        var nest = tribe.Nest is { } coords ? Xform.ToMapCoordinates(coords) : here;
        var away = here.Position - nest.Position;
        if (away.LengthSquared() < 0.01f)
            away = _random.NextAngle().ToVec();

        away = Vector2.Normalize(away);
        var destination = nest.Position + away * (tribe.NestTiles + ThrowBeyond);
        Hands.TryDrop(uid, rubbish);
        _throwing.TryThrow(rubbish, destination - here.Position, ThrowSpeed, uid, compensateFriction: true);
    }

    public override void End(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        base.End(ent, action);
        if (TryGetErrand(ent, out var errand))
        {
            errand.Social.Working = null;
            errand.Social.Chore = CFChoreKind.None;
        }
    }
}
