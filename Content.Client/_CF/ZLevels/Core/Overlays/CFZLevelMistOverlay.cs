using System.Numerics;
using Content.Client.Parallax;
using Content.Client.Viewport;
using Content.Shared.CCVar;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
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
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly CFSharedZLevelsSystem _zLevels;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    private static readonly ProtoId<ShaderPrototype> MistShader = "CFZMist";

    private static readonly Vector2 Wind = new(0.55f, -0.2f);
    private const float ChurnSpeed = 0.035f;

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

        // The sixth map can be outside PVS. Only its depth entry is needed here.
        return eye.Depth == eye.LowestDepth &&
               _zLevels.TryGetMapNetwork(args.MapUid, out var network) &&
               network.Comp.ZLevelByEntity.TryGetValue(args.MapUid, out var depth) &&
               Closes(eye.Depth, eye.LowestDepth, network.Comp.ZLevels.ContainsKey(depth - 1));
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
        var light = Vector3.One;
        if (_entity.TryGetComponent<MapLightComponent>(args.MapUid, out var mapLight))
            light = new Vector3(mapLight.AmbientLightColor.R, mapLight.AmbientLightColor.G, mapLight.AmbientLightColor.B);

        var bounds = args.WorldBounds;
        var time = (float) _timing.RealTime.TotalSeconds;

        _shader.SetParameter("corner_bl", bounds.BottomLeft);
        _shader.SetParameter("corner_br", bounds.BottomRight);
        _shader.SetParameter("corner_tl", bounds.TopLeft);
        _shader.SetParameter("corner_tr", bounds.TopRight);
        _shader.SetParameter("drift", Wind * time);
        _shader.SetParameter("churn", ChurnSpeed * time);
        _shader.SetParameter("ambient", light);
        var underground = UnderGround(args.MapUid);
        var sky = !underground && _config.GetCVar(CCVars.ParallaxEnabled) &&
                  _entity.System<ParallaxSystem>().GetParallax(args.MapUid) == "Sky";
        _shader.SetParameter("underground", underground ? 1f : 0f);
        _shader.SetParameter("sky_parallax", sky ? 1f : 0f);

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
