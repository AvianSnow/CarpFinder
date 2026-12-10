using System.Numerics;
using Content.Shared.CF.Character;
using Robust.Client.GameObjects;

namespace Content.Client.CF.Character;

/// <summary>
/// Draws a character as big as its build says: the sprite is scaled by height, and widened by width as well.
/// </summary>
public sealed partial class CFBodySizeSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFBodySizeComponent> ent, ref ComponentStartup args) => Apply(ent);

    [SubscribeLocalEvent]
    private void OnState(Entity<CFBodySizeComponent> ent, ref AfterAutoHandleStateEvent args) => Apply(ent);

    public void Apply(Entity<CFBodySizeComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        _sprite.SetScale((ent.Owner, sprite), new Vector2(ent.Comp.Width * ent.Comp.Height, ent.Comp.Height));
    }
}
