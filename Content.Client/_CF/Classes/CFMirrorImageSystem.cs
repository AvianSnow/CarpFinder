using Content.Shared.CF.Classes;
using Robust.Client.GameObjects;

namespace Content.Client.CF.Classes;

/// <summary>Draws a mirror image as its owner, faded.</summary>
public sealed partial class CFMirrorImageSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    [SubscribeLocalEvent]
    private void OnState(Entity<CFMirrorImageComponent> image, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp(image.Comp.Original, out SpriteComponent? original) || !TryComp(image, out SpriteComponent? sprite))
            return;

        _sprites.CopySprite((image.Comp.Original, original), (image, sprite));
        _sprites.SetColor((image, sprite), original.Color.WithAlpha(0.6f));
    }
}
