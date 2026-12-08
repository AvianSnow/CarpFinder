using System.Linq;
using System.Numerics;
using Content.Shared.CF.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client.CF.Effects;

/// <summary>
/// Draws a <see cref="CFBeamVfxComponent"/>: its sprite tiled along the line, stepping through the states
/// once while it fades.
/// </summary>
public sealed partial class CFBeamVfxVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        // After the engine has moved everything to where this frame shows it, or the line would be a frame behind.
        UpdatesAfter.Add(typeof(TransformSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFBeamVfxComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var beam, out var sprite))
        {
            if (beam.Length <= 0f || beam.States.Count == 0)
                continue;

            Entity<SpriteComponent?> ent = (uid, sprite);
            var length = Follow(uid, beam);
            if (beam.BuiltLength != length)
                Build(ent, beam, length);

            var progress = beam.Duration <= 0f
                ? 1f
                : (float)(now - beam.StartsAt).TotalSeconds / beam.Duration;
            if (progress < 0f || progress >= 1f)
            {
                _sprite.SetVisible(ent, false);
                continue;
            }

            var state = beam.States[Math.Min((int)(progress * beam.States.Count), beam.States.Count - 1)];
            for (var i = 0; i < Pieces(beam); i++)
            {
                _sprite.LayerSetRsiState(ent, i, state);
            }

            // Bright at first, then gone quickly at the end.
            _sprite.SetColor(ent, Color.White.WithAlpha(1f - progress * progress));
            _sprite.SetVisible(ent, true);
        }
    }

    /// <summary>
    /// Puts a line that joins two creatures between where this client shows them, and returns how long it is.
    /// The server places it too, but it shows the player's own character behind where the player sees it.
    /// </summary>
    private float Follow(EntityUid uid, CFBeamVfxComponent beam)
    {
        if (beam.From is not { } from || beam.To is not { } to || !Exists(from) || !Exists(to))
            return beam.Length;

        var start = _transform.GetMapCoordinates(from);
        var end = _transform.GetMapCoordinates(to);
        var line = end.Position - start.Position;
        var length = line.Length();
        if (start.MapId != end.MapId || start.MapId != Transform(uid).MapID || length < 0.1f)
            return beam.Length;

        _transform.SetWorldPositionRotation(uid, start.Position + line / 2f, line.ToWorldAngle());
        return length;
    }

    private static int Pieces(CFBeamVfxComponent beam)
    {
        return Math.Max(1, (int)MathF.Ceiling(beam.BuiltLength));
    }

    /// <summary>One piece of the sprite per tile of the line, squeezed a little so they end where the line does.</summary>
    private void Build(Entity<SpriteComponent?> ent, CFBeamVfxComponent beam, float length)
    {
        beam.BuiltLength = length;
        var pieces = Pieces(beam);
        var piece = length / pieces;
        var have = ent.Comp!.AllLayers.Count();
        for (var i = 0; i < pieces; i++)
        {
            if (i >= have)
            {
                _sprite.AddLayer(ent,
                    new PrototypeLayerData { State = beam.States[0], Shader = "unshaded" },
                    null);
            }

            _sprite.LayerSetOffset(ent, i, new Vector2(0f, -length / 2f + piece * (i + 0.5f)));
            _sprite.LayerSetScale(ent, i, new Vector2(1f, piece));
            _sprite.LayerSetVisible(ent, i, true);
        }

        // The line grew shorter: the pieces past its end are not drawn.
        for (var i = pieces; i < have; i++)
        {
            _sprite.LayerSetVisible(ent, i, false);
        }
    }
}
