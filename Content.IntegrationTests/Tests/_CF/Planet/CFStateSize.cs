using System;
using System.Collections.Generic;
using System.IO;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>
/// How many bytes an entity costs a client that has never seen it: every networked component's full state, serialized
/// as the engine does, and compressed as a game state is before it is cut into packets. Since engine v299.1.0 a state
/// goes unreliably in at most 128 packets of <c>net.mtu</c> bytes (700 by default), and one that does not fit is never
/// delivered, so a grid's full state has to stay well under that.
/// </summary>
public static class CFStateSize
{
    /// <summary>The engine's default <c>net.pvs_compress_level</c>.</summary>
    public const int CompressLevel = 3;

    public readonly record struct Size(int Raw, int Compressed, int Tiles, int Fixtures, Dictionary<string, int> ByComponent);

    /// <summary>The full state of each entity, serialized into one stream as one game state would hold them.</summary>
    public static byte[] Serialize(IEntityManager entities, IRobustSerializer serializer, IEnumerable<EntityUid> uids,
        Dictionary<string, int> byComponent = null)
    {
        using var stream = new MemoryStream();
        foreach (var uid in uids)
        {
            foreach (var component in entities.GetNetComponents(uid))
            {
                var comp = component.component;
                if (!comp.NetSyncEnabled)
                    continue;

                var state = entities.GetComponentState(entities.EventBus, comp, null, GameTick.Zero);
                if (state == null)
                    continue;

                var before = stream.Length;
                serializer.Serialize(stream, state);
                if (byComponent == null)
                    continue;

                // Each component compressed alone: a little more than its share of the whole, but it ranks them.
                var name = entities.ComponentFactory.GetComponentName(comp.GetType());
                var part = stream.GetBuffer().AsSpan((int) before, (int) (stream.Length - before)).ToArray();
                byComponent[name] = byComponent.GetValueOrDefault(name) + Compress(part);
            }
        }

        return stream.ToArray();
    }

    public static int Compress(byte[] raw)
    {
        if (raw.Length == 0)
            return 0;

        using var context = new ZStdCompressionContext();
        var buffer = new byte[ZStd.CompressBound(raw.Length)];
        return context.Compress(buffer, raw, CompressLevel);
    }

    public static Size Measure(IEntityManager entities, IRobustSerializer serializer, EntityUid uid)
    {
        var byComponent = new Dictionary<string, int>();
        var raw = Serialize(entities, serializer, new[] { uid }, byComponent);
        var tiles = 0;
        if (entities.TryGetComponent(uid, out MapGridComponent grid))
        {
            var all = entities.System<SharedMapSystem>().GetAllTiles(uid, grid);
            while (all.MoveNext(out _))
            {
                tiles++;
            }
        }

        var fixtures = entities.TryGetComponent(uid, out FixturesComponent fix) ? fix.FixtureCount : 0;
        return new Size(raw.Length, Compress(raw), tiles, fixtures, byComponent);
    }
}
