using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.CF.Combat;

/// <summary>Each visible member belongs to the same body, health pool and controller.</summary>
public sealed partial class CFFormationVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private static readonly SpriteSpecifier.Rsi Rat = new(new ResPath("_CF/Mobs/Creatures/Animal/rat.rsi"), "rat");
    private static readonly SpriteSpecifier.Rsi Shambler = new(new ResPath("_CF/Mobs/Species/Zombie/parts.rsi"), "full");
    private readonly Dictionary<EntityUid, (int Count, bool Column)> _shown = new();

    [SubscribeLocalEvent]
    private void OnRemove(Entity<CFFormationComponent> ent, ref ComponentRemove args)
    {
        _shown.Remove(ent.Owner);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<CFFormationComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var group, out var sprite))
        {
            var count = _mobs.IsAlive(uid) ? group.Troop ? group.Segments * 4 : 9 : 1;
            var state = (count, group.Column);
            if (_shown.TryGetValue(uid, out var previous) && previous == state)
                continue;

            _shown[uid] = state;
            Entity<SpriteComponent?> body = (uid, sprite);
            for (var i = 0; i < (group.Troop ? 16 : 9); i++)
            {
                var index = 0;
                if (i > 0)
                {
                    var key = $"cf-formation-{i}";
                    if (!_sprites.LayerMapTryGet(body, key, out index, false))
                    {
                        if (i >= count)
                            continue;
                        index = _sprites.AddLayer(body, group.Troop ? Shambler : Rat);
                        _sprites.LayerMapSet(body, key, index);
                    }
                    _sprites.LayerSetVisible(body, index, i < count);
                }

                if (i >= count)
                    continue;

                var offset = group.Troop
                    ? group.Center(i / 4) + new Vector2(i % 2 - 0.5f, i / 2 % 2 - 0.5f)
                    : new Vector2((i % 3 - 1) * 0.57f, (i / 3 - 1) * 0.54f + (i % 2) * 0.12f);
                _sprites.LayerSetOffset(body, index, count == 1 ? Vector2.Zero : offset);
                if (!group.Troop)
                    _sprites.LayerSetScale(body, index, new Vector2(0.65f));
            }
        }
    }
}
