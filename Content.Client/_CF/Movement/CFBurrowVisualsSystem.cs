using System.Numerics;
using Content.Shared.CF.Movement;
using Content.Shared.CF.Terrain;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.Client.CF.Movement;

/// <summary>Both player input and GOAP drive SpriteMovement. Burrowing only changes the sprite.</summary>
public sealed partial class CFBurrowVisualsSystem : EntitySystem
{
    private const string Soil = "cf-burrow-soil";
    private const string Debris = "cf-burrow-debris";

    // TheShuEd, CC-BY-SA-3.0 and CC-BY-SA-4.0 respectively. See each RSI's meta.json.
    private static readonly SpriteSpecifier.Rsi Mound = new(new ResPath("_CF/Structures/Storage/dirt_pit.rsi"), "base");
    private static readonly SpriteSpecifier.Rsi Clods = new(new ResPath("_CP14/Effects/material_splash.rsi"), "dirt1");

    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<CFBurrowerComponent, SpriteMovementComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var movement, out var sprite, out var transform))
        {
            var digging = movement.IsMoving && _mobs.IsAlive(uid)
                && CompOrNull<CFTerrainWalkerComponent>(uid)?.Water is null or CFWaterState.Dry
                && TryComp(uid, out PhysicsComponent? body) && body.BodyStatus == BodyStatus.OnGround
                && _turf.GetTileRef(transform.Coordinates) is { } tile
                && SoftGround(_turf.GetContentTileDefinition(tile).ID);
            Show((uid, sprite), Soil, Mound, -0.20f, digging);
            Show((uid, sprite), Debris, Clods, -0.10f, digging);
        }
    }

    private static bool SoftGround(string id) =>
        id is "CFFloorDirt" or "CFFloorDirtSeedbed" or "CFFloorSand" or "CFFloorMycelium" or "CFFloorMyceliumLight"
        || id.StartsWith("CFFloorGrass", StringComparison.Ordinal);

    private void Show(Entity<SpriteComponent?> sprite, string key, SpriteSpecifier.Rsi shape, float y, bool show)
    {
        if (!_sprites.LayerMapTryGet(sprite, key, out var index, false))
        {
            if (!show)
                return;

            index = _sprites.AddLayer(sprite, shape);
            _sprites.LayerMapSet(sprite, key, index);
            _sprites.LayerSetOffset(sprite, index, new Vector2(0, y));
        }

        if (_sprites.TryGetLayer(sprite, index, out var layer, false) && layer.Visible != show)
            _sprites.LayerSetVisible(layer, show);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFBurrowerComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        _sprites.RemoveLayer((ent.Owner, sprite), Debris, false);
        _sprites.RemoveLayer((ent.Owner, sprite), Soil, false);
    }
}
