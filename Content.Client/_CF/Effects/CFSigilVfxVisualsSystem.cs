using Content.Shared.CF.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client.CF.Effects;

/// <summary>
/// Draws a <see cref="CFSigilVfxComponent"/>: it steps the sprite through the states that draw it in, holds it
/// while it pulses, and steps through the states that take it apart as its time ends.
/// </summary>
public sealed partial class CFSigilVfxVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFSigilVfxComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var sigil, out var sprite))
        {
            Entity<SpriteComponent?> ent = (uid, sprite);
            var state = State(sigil, now, out var alpha);
            if (state == null)
            {
                _sprite.SetVisible(ent, false);
                continue;
            }

            _sprite.LayerSetRsiState(ent, 0, state);
            _sprite.SetColor(ent, Color.White.WithAlpha(alpha));
            _sprite.SetVisible(ent, true);
        }
    }

    /// <summary>The state a sigil shows at a moment and how bright, or null when it shows nothing.</summary>
    public static string? State(CFSigilVfxComponent sigil, TimeSpan now, out float alpha)
    {
        alpha = 1f;
        var since = (float) (now - sigil.StartedAt).TotalSeconds;
        var left = (float) (sigil.EndsAt - now).TotalSeconds;
        if (since < 0f || left <= 0f || sigil.FrameTime <= 0f)
            return null;

        // Coming apart wins: a sigil ended early leaves from wherever it had got to.
        var vanish = sigil.Vanish.Count * sigil.FrameTime;
        if (left < vanish && sigil.Vanish.Count > 0)
            return sigil.Vanish[Math.Clamp((int) ((vanish - left) / sigil.FrameTime), 0, sigil.Vanish.Count - 1)];

        var appear = sigil.Appear.Count * sigil.FrameTime;
        if (since < appear && sigil.Appear.Count > 0)
            return sigil.Appear[Math.Clamp((int) (since / sigil.FrameTime), 0, sigil.Appear.Count - 1)];

        if (sigil.Hold.Count == 0)
            return null;

        var held = since - appear;
        alpha = 1f - sigil.Pulse * (0.5f - 0.5f * MathF.Cos(held * MathF.Tau / 1.6f));
        var frame = sigil.HoldFrameTime <= 0f ? 0 : (int) (held / sigil.HoldFrameTime);
        return sigil.Hold[frame % sigil.Hold.Count];
    }
}
