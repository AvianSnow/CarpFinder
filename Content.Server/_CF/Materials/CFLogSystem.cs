using Content.Shared.CF.Gathering;
using Content.Shared.Containers;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Random;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;

namespace Content.Server.CF.Materials;

public sealed partial class CFLogSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private RandomHelperSystem _randomHelper = default!;
    [Dependency] private SharedToolSystem _toolSystem = default!;
    [Dependency] private CFToolWorkSystem _toolWork = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CFLogComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<CFLogComponent> ent, ref InteractUsingEvent args)
    {
        // An axe splits it, as well as anything with the tool quality.
        if (args.Handled
            || !_toolWork.Does(args.Used, CFToolWork.Chop) && !_toolSystem.HasQuality(args.Used, ent.Comp.ToolQuality))
            return;

        var inContainer = _containerSystem.IsEntityInContainer(ent.Owner);
        var coordinates = Transform(ent.Owner).Coordinates;

        for (var i = 0; i < ent.Comp.SpawnCount; i++)
        {
            var plank = SpawnAttachedTo(ent.Comp.SpawnedPrototype, coordinates);

            if (inContainer)
            {
                _handsSystem.PickupOrDrop(args.User, plank);
                continue;
            }

            var xform = Transform(plank);
            _containerSystem.AttachParentToContainerOrGrid((plank, xform));
            _transform.SetLocalRotation(plank, Angle.Zero, xform);
            _randomHelper.RandomOffset(plank, 0.25f);
        }

        QueueDel(ent);
        args.Handled = true;
    }
}
