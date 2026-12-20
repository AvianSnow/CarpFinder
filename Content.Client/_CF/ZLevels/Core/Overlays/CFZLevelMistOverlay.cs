using System.Numerics;
using Content.Client.Parallax;
using Content.Client.Viewport;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CF.ZLevels.Core.Overlays;

/// <summary>
/// Only <see cref="CFSharedZLevelsSystem.MaxZLevelsBelowRendering"/> levels below the eye are sent and drawn. Where
/// more levels lie under the lowest of them, this closes the view: a deck of cloud in the sky, a dark mist under
/// ground. It is drawn under that lowest level's own floor, so it shows only through its openings.
/// </summary>
public sealed partial class CFZLevelMistOverlay : Overlay
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly CFSharedZLevelsSystem _zLevels;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    private static readonly ProtoId<ShaderPrototype> MistShader = "CFZMist";

    private static readonly Vector2 Wind = new(0.55f, -0.2f);
    private const float ChurnSpeed = 0.035f;

    // Cloud takes the colour of the daylight on its level, and never goes darker than this at night.
    private const float CloudFloor = 0.22f;
    private const float CloudCover = 0.86f;

    // Mist under ground has no daylight to take a colour from.
    private static readonly Vector3 MistLow = new(0.035f, 0.04f, 0.055f);
    private static readonly Vector3 MistHigh = new(0.15f, 0.165f, 0.2f);
    private const float MistCover = 0.92f;

    public CFZLevelMistOverlay()
    {
        IoCManager.InjectDependencies(this);
        _zLevels = _entity.System<CFSharedZLevelsSystem>();
        _shader = _proto.Index(MistShader).InstanceUnique();

        // Over the sky's parallax, under the level's tiles.
        ZIndex = ParallaxSystem.ParallaxZIndex + 1;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return false;

        // The player's own level is never the cut: a level with openings draws the ones under it.
        if (args.Viewport.Eye is not ScalingViewport.ZEye eye)
            return false;

        return Closes(eye.Depth, eye.LowestDepth, _zLevels.TryMapDown(args.MapUid, out _));
    }

    /// <summary>
    /// Whether the view is closed under a level: it is the lowest one drawn, as far down as drawing goes, and the
    /// world goes on below it.
    /// </summary>
    public static bool Closes(float depth, float lowestDepth, bool levelBelow)
    {
        return levelBelow && depth == lowestDepth && depth <= -CFSharedZLevelsSystem.MaxZLevelsBelowRendering;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var low = MistLow;
        var high = MistHigh;
        var cover = MistCover;

        if (!UnderGround(args.MapUid))
        {
            var light = new Vector3(1f, 1f, 1f);
            if (_entity.TryGetComponent<MapLightComponent>(args.MapUid, out var mapLight))
                light = new Vector3(mapLight.AmbientLightColor.R, mapLight.AmbientLightColor.G, mapLight.AmbientLightColor.B);

            light = Vector3.Max(light, new Vector3(CloudFloor));
            high = Vector3.Min(light * 1.05f, Vector3.One);
            low = light * new Vector3(0.62f, 0.68f, 0.8f);
            cover = CloudCover;
        }

        var bounds = args.WorldBounds;
        var time = (float) _timing.RealTime.TotalSeconds;

        _shader.SetParameter("corner_bl", bounds.BottomLeft);
        _shader.SetParameter("corner_br", bounds.BottomRight);
        _shader.SetParameter("corner_tl", bounds.TopLeft);
        _shader.SetParameter("corner_tr", bounds.TopRight);
        _shader.SetParameter("drift", Wind * time);
        _shader.SetParameter("churn", ChurnSpeed * time);
        _shader.SetParameter("color_low", low);
        _shader.SetParameter("color_high", high);
        _shader.SetParameter("cover", cover);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(bounds, Color.White);
        handle.UseShader(null);
    }

    /// <summary>
    /// A level of earth, which is a biome of dirt and rock, has mist under it. Every other level is open sky or the
    /// ground under it, with cloud.
    /// </summary>
    private bool UnderGround(EntityUid map)
    {
        return _entity.HasComponent<BiomeComponent>(map);
    }
}
