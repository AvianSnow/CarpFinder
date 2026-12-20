using Content.Shared.Buckle.Components;
using Content.Shared.CF.Character;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Terrain;

/// <summary>Open water under the creature's tile. A bridge on that tile covers it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFWaterTileComponent : Component;

[Serializable, NetSerializable]
public enum CFWaterState : byte
{
    Dry,
    Swimming,
    Submerged,
    Walking,
}

/// <summary>Calm lakes. RMC-14 inspired the cover check, Trieste-Port the separate submerged state.</summary>
public sealed partial class CFWaterSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> Catwalk = "Catwalk";

    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public bool OpenWater(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var water = false;
        var entities = _map.GetAnchoredEntities(gridUid, grid, tile);
        while (entities.MoveNext(out var other))
        {
            if (_tags.HasTag(other.Value, Catwalk))
                return false;

            water |= HasComp<CFWaterTileComponent>(other.Value);
        }

        return water;
    }

    public CFWaterState State(EntityUid uid, TransformComponent transform, CFTerrainWalkerComponent? walker)
    {
        if (transform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid)
            || CompOrNull<BuckleComponent>(uid)?.Buckled == true)
            return CFWaterState.Dry;

        var tile = _map.TileIndicesFor(gridUid, grid, transform.Coordinates);
        if (!OpenWater(gridUid, grid, tile))
            return CFWaterState.Dry;

        if (walker?.WalkOnWater == true)
            return CFWaterState.Walking;

        // A swimmer keeps their head above water. A prone creature can still breathe at the shoreline.
        if (HasComp<KnockedDownComponent>(uid)
            && OpenWater(gridUid, grid, tile + Vector2i.Up)
            && OpenWater(gridUid, grid, tile + Vector2i.Down)
            && OpenWater(gridUid, grid, tile + Vector2i.Left)
            && OpenWater(gridUid, grid, tile + Vector2i.Right))
            return CFWaterState.Submerged;

        return CFWaterState.Swimming;
    }

    public void Enter(EntityUid uid, CFTerrainWalkerComponent walker, CFWaterState state)
    {
        if (state == CFWaterState.Submerged && !walker.WaterBreathing)
            _popup.PopupEntity(Loc.GetString("cf-water-hold-breath"), uid, uid, PopupType.MediumCaution);
        else if (walker.Water == CFWaterState.Submerged && !walker.WaterBreathing)
            _popup.PopupEntity(Loc.GetString("cf-water-surface"), uid, uid);

        walker.Water = state;
        walker.AirUntil = default;
        if (state != CFWaterState.Submerged || walker.WaterBreathing)
            return;

        var constitution = CompOrNull<CFAbilityScoreComponent>(uid)?.GetModifier(CFAbility.Constitution) ?? 0;
        var rounds = Math.Max(1, 5 + constitution) * walker.BreathMultiplier;
        walker.AirUntil = _timing.CurTime + TimeSpan.FromSeconds(6 * rounds);
    }

    public static float MovementMultiplier(CFTerrainWalkerComponent walker, int landSpeed)
    {
        if (walker.Water == CFWaterState.Walking)
            return 0.5f;

        // In calm water the Swim action gets an automatic critical success.
        var feet = walker.SwimFeet > 0 ? walker.SwimFeet : 15 + Math.Max(0, landSpeed / 20 - 1) * 5;
        return feet / (float) Math.Max(5, landSpeed);
    }
}
