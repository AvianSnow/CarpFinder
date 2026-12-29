using Content.Shared.CF.Effects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client.CF.Effects;

/// <summary>
/// Draws a glowing ring where an active aura ends, so everyone can see it. The ring sits on the owner's drawn position,
/// so it glides with them instead of jumping from tile to tile, and its radius is <see cref="CFAuraSystem.Radius"/>,
/// the same circle the server counts creatures in. One ring for each size on each side: blue where the aura helps its
/// owner's allies, red where it works on the owner's enemies. The colours say what the ring does, so they are not the
/// UI theme's.
/// </summary>
public sealed partial class CFAuraOverlaySystem : EntitySystem
{
    private static readonly Color AllyColor = Color.FromHex("#90C8FF");
    private static readonly Color EnemyColor = Color.FromHex("#FF7A6B");

    /// <summary>
    /// How far inside the allies' ring the enemies' ring is drawn where both are the same size, in tiles, so neither
    /// hides the other.
    /// </summary>
    private const float SharedInset = 0.14f;

    /// <summary>How far inward each pass of the ring is drawn, in tiles. Lines are one pixel wide, so this thickens it.</summary>
    private static readonly float[] Passes = { 0f, 0.03f, 0.06f };

    /// <summary>How strongly the inside of the ring is tinted, on top of the pulse.</summary>
    private const float FillAlpha = 0.05f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new AuraOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<AuraOverlay>();
    }

    private void Draw(in OverlayDrawArgs args)
    {
        var pulse = 0.75f + 0.25f * MathF.Sin((float) _timing.RealTime.TotalSeconds * 3f);
        var handle = args.WorldHandle;

        var map = args.MapId;
        var bounds = args.WorldAABB;
        void DrawBorder(TransformComponent xform, int size, Color tone, float inset = 0f)
        {
            if (xform.MapID != map)
                return;

            var center = _transform.GetWorldPosition(xform);
            var radius = CFAuraSystem.Radius(size) - inset;
            if (!bounds.Enlarged(radius).Contains(center))
                return;

            handle.DrawCircle(center, radius, tone.WithAlpha(FillAlpha * pulse));
            var color = tone.WithAlpha(pulse);
            foreach (var pass in Passes)
                handle.DrawCircle(center, radius - pass, color, filled: false);
        }

        var query = EntityQueryEnumerator<CFAuraComponent, TransformComponent>();
        while (query.MoveNext(out _, out var aura, out var xform))
        {
            if (!aura.Active)
                continue;

            if (aura.CarriedBannerFeet > 0 && TryComp(aura.BannerBearer, out TransformComponent? bearer))
                DrawBorder(bearer, aura.CarriedBannerFeet, AllyColor);

            foreach (var size in aura.AllySizes)
                DrawBorder(xform, size, AllyColor);

            foreach (var size in aura.EnemySizes)
                DrawBorder(xform, size, EnemyColor, aura.AllySizes.Contains(size) ? SharedInset : 0f);
        }
    }

    private sealed class AuraOverlay : Overlay
    {
        private readonly CFAuraOverlaySystem _system;
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

        public AuraOverlay(CFAuraOverlaySystem system)
        {
            _system = system;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            _system.Draw(args);
        }
    }
}
