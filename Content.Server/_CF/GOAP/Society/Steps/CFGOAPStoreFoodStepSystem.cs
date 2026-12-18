using System.Linq;
using Content.Shared.CF.GOAP;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server.CF.GOAP.Society.Steps;

/// <summary>
/// Carries the food it holds home and puts it in a store with room, for the rest of the tribe to eat from. The
/// tribe's count of what the store holds goes up with it, so nobody has to open the crate to know.
/// </summary>
public sealed partial class CFGOAPStoreFoodStepSystem : CFGOAPErrandStepSystem
{
    [Dependency] private SharedStorageSystem _storage = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.StoreFood;

    protected override bool TryPick(CFErrand errand, CFGOAPActionPrototype action, out EntityUid target)
    {
        target = default;
        var here = Xform.GetMapCoordinates(errand.Uid);

        // Emptying the pack: to a store that is not the pack, or not at all.
        if (action.FromPack)
            return Tribes.TryPackedFood(errand.Uid, out var packed) && Tribes.TryFindStore(errand.Tribe.Comp, packed, here, out target);

        if (!Tribes.TryHeldFood(errand.Uid, out var food))
            return false;

        // Food the tribe can still work on is worked on first. Ending here lets thinking plan that stage. A farmer or
        // a gatherer delivers it as it is: working it is the cook's job.
        if (!action.Raw && Tribes.Stage(food) != CFFoodStage.Ready && Society.TryFindStation(errand.Uid, errand.Tribe.Comp, here, food, out _))
            return false;

        // With no store that has room, the pack on its own back.
        return Tribes.TryFindStore(errand.Tribe.Comp, food, here, out target, errand.Uid);
    }

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        base.Begin(ent, action);

        // A store serves everyone at once.
        if (TryGetErrand(ent, out var errand) && errand.Social.Errand is { } store)
            Tribes.Release(errand.Tribe.Comp, store, ent);
    }

    protected override bool Finish(CFErrand errand, EntityUid target, CFGOAPActionPrototype action)
    {
        var tribe = errand.Tribe.Comp;
        if (Tribes.TryHeldFood(errand.Uid, out var food) && _storage.Insert(target, food, out _, user: errand.Uid))
            Tribes.NoteStored(tribe, target, food);

        // A farmer or a gatherer at the store empties its pack of food too, while there is room. Never into the pack.
        if ((action.Raw || action.FromPack)
            && Tribes.TryGetPack(errand.Uid, out var pack)
            && pack != target
            && TryComp(pack, out StorageComponent? packed))
        {
            foreach (var item in packed.Container.ContainedEntities.ToArray())
            {
                if (!Tribes.IsFood(item) || !_storage.CanInsert(target, item, out _))
                    continue;

                if (!_storage.Insert(target, item, out _, user: errand.Uid, playSound: false))
                    continue;

                Tribes.NoteTaken(tribe, pack, item);
                Tribes.NoteStored(tribe, target, item);
            }
        }

        return true;
    }
}
