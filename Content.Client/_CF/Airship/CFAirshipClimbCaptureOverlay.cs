using Content.Shared.CF.Airship;
using System.Numerics;
using Content.Client.Graphics;
using Content.Client.Parallax;
using Content.Shared.CF.Adventure;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Airship;

/// <summary>
/// Copies the screen just after the sky is drawn, in the pass of a level holding a climbing airship whose real floor is covered:
/// at that moment the screen holds what lies under the ship, the levels below already drawn by the z-level render loop
/// or the sky. <see cref="CFAirshipClimbFloorOverlay"/> paints it over the ship's real floor. The engine's own screen
/// copy is shared and later effects overwrite it, so it is copied at once into a target of our own, one per viewport.
/// Nothing is copied while no such ship is in view.
/// </summary>
public sealed partial class CFAirshipClimbCaptureOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CopyShader = "CFScreenCopy";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly CFAirshipClimbVisualsSystem _visuals;
    private readonly OverlayResourceCache<CachedCopy> _copies = new();
    private readonly ShaderInstance _copyShader;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public override bool RequestScreenTexture => true;

    public CFAirshipClimbCaptureOverlay()
    {
        IoCManager.InjectDependencies(this);
        _visuals = _entities.System<CFAirshipClimbVisualsSystem>();
        _copyShader = _prototypes.Index(CopyShader).InstanceUnique();

        // After the sky, which a ship on the lowest level in view has under it.
        ZIndex = ParallaxSystem.ParallaxZIndex + 1;
    }

    /// <summary>Whether a ship on that map is drawn at another size now, with its real floor to cover.</summary>
    public bool AnyCovered(MapId map)
    {
        var query = _entities.EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out _, out var climb, out _, out var xform))
        {
            if (xform.MapID == map && _visuals.CoversFloors &&
                (_visuals.FactorOf(climb) != 1f || _visuals.VerticalOffsetOf(climb) != 0f))
                return true;
        }

        return false;
    }

    /// <summary>The copy taken for this viewport in the pass of that map, if there is one. It only fits that pass.</summary>
    public bool TryGetCopy(IClydeViewport viewport, MapId map, out Texture copy)
    {
        var cached = _copies.GetForViewport(viewport, static _ => new CachedCopy());
        if (cached.Target is { } target && cached.Map == map)
        {
            copy = target.Texture;
            return true;
        }

        copy = default!;
        return false;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var cached = _copies.GetForViewport(args.Viewport, static _ => new CachedCopy());
        cached.Map = MapId.Nullspace;

        // Asked before the engine copies the screen, so nothing is copied for a pass with no ship to cover.
        return AnyCovered(args.MapId);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture is not { } screen)
            return;

        var cached = _copies.GetForViewport(args.Viewport, static _ => new CachedCopy());
        var size = args.Viewport.RenderTarget.Size;
        if (cached.Target?.Size != size)
        {
            cached.Target?.Dispose();
            cached.Target = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "cf-airship-cover");
        }

        // The target is drawn in its own pixels, and the shader reads the screen at the same pixel, so the copy is
        // laid out as the screen is, whatever the eye's position, zoom or rotation.
        var handle = args.WorldHandle;
        _copyShader.SetParameter("SCREEN_TEXTURE", screen);
        handle.RenderInRenderTarget(cached.Target, () =>
        {
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_copyShader);
            handle.DrawRect(new Box2(Vector2.Zero, size), Color.White);
            handle.UseShader(null);
        }, Color.Transparent);

        cached.Map = args.MapId;
    }

    protected override void DisposeBehavior()
    {
        _copies.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedCopy : IDisposable
    {
        public IRenderTexture? Target;
        public MapId Map = MapId.Nullspace;

        public void Dispose()
        {
            Target?.Dispose();
            Target = null;
        }
    }
}
