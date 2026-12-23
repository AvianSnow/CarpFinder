using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.CF.Combat;

/// <summary>Reposition troop members only. A swarm always uses its single baked sprite.</summary>
public sealed partial class CFFormationVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private MobStateSystem _mobs = default!;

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
            if (!group.Troop)
                continue;

            var count = _mobs.IsAlive(uid) ? group.Segments * 4 : 1;
            var state = (count, group.Column);
            if (_shown.TryGetValue(uid, out var previous) && previous == state)
                continue;

            _shown[uid] = state;
            Entity<SpriteComponent?> body = (uid, sprite);
            for (var i = 0; i < 16; i++)
            {
                var index = 0;
                if (i > 0)
                {
                    var key = $"cf-formation-{i}";
                    if (!_sprites.LayerMapTryGet(body, key, out index, false))
                    {
                        if (i >= count)
                            continue;
                        index = _sprites.AddLayer(body, Shambler);
                        _sprites.LayerMapSet(body, key, index);
                    }
                    _sprites.LayerSetVisible(body, index, i < count);
                }

                if (i >= count)
                    continue;

                var offset = group.Center(i / 4) + new Vector2(i % 2 - 0.5f, i / 2 % 2 - 0.5f);
                _sprites.LayerSetOffset(body, index, count == 1 ? Vector2.Zero : offset);
            }
        }
    }
}
