using Content.Shared.CF.ZLevels.Flight;
using Robust.Client.GameObjects;

namespace Content.Client.CF.Items;

/// <summary>Draws the wings of a creature that flies for a while, over everything it wears.</summary>
public sealed partial class CFBorrowedWingsSystem : EntitySystem
{
    private const string LayerKey = "cf-borrowed-wings-";

    /// <summary>The most layers a pair of wings has.</summary>
    private const int Most = 3;

    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnState(Entity<CFBorrowedFlightComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        Clear((ent, sprite));
        for (var i = 0; i < ent.Comp.Wings.Count && i < Most; i++)
        {
            var layer = _sprite.AddLayer((ent.Owner, sprite), ent.Comp.Wings[i]);
            _sprite.LayerMapSet((ent.Owner, sprite), LayerKey + i, layer);
            _sprite.LayerSetColor((ent.Owner, sprite), layer, ent.Comp.Color);
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFBorrowedFlightComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp(ent, out SpriteComponent? sprite))
            Clear((ent, sprite));
    }

    private void Clear(Entity<SpriteComponent> ent)
    {
        for (var i = 0; i < Most; i++)
        {
            _sprite.RemoveLayer((ent.Owner, ent.Comp), LayerKey + i, false);
        }
    }
}
