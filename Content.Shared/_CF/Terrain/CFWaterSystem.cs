using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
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
public sealed partial class CFWaterTileComponent : Component
{
    /// <summary>Zero gives calm water. Set a positive DC for hazardous water.</summary>
    [DataField] public int SwimDc;

    /// <summary>Direction in the tile's local frame. Rotating a tile or its grid rotates the current.</summary>
    [DataField] public Direction Current = Direction.South;
    [DataField] public int CurrentFeet;
}

[Serializable, NetSerializable]
public enum CFWaterState : byte
{
    Dry,
    Swimming,
    Submerged,
    Walking,
    Sprinting,
}

/// <summary>Calm lakes. RMC-14 inspired the cover check, Trieste-Port the separate submerged state.</summary>
public sealed partial class CFWaterSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> Catwalk = "Catwalk";

    [Dependency] private CFStanceSystem _stances = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public bool OpenWater(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        return TryOpenWater(gridUid, grid, tile, out _);
    }

    private bool TryOpenWater(EntityUid gridUid, MapGridComponent grid, Vector2i tile, out Entity<CFWaterTileComponent> water)
    {
        water = default;
        var entities = _map.GetAnchoredEntities(gridUid, grid, tile);
        while (entities.MoveNext(out var other))
        {
            if (_tags.HasTag(other.Value, Catwalk))
                return false;

            if (TryComp(other.Value, out CFWaterTileComponent? found))
                water = (other.Value, found);
        }

        return water.Owner.IsValid();
    }

    public CFWaterState State(EntityUid uid, TransformComponent transform, CFTerrainWalkerComponent? walker,
        out Entity<CFWaterTileComponent> water)
    {
        water = default;
        if (transform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid)
            || CompOrNull<BuckleComponent>(uid)?.Buckled == true)
            return CFWaterState.Dry;

        var tile = _map.TileIndicesFor(gridUid, grid, transform.Coordinates);
        if (!TryOpenWater(gridUid, grid, tile, out water))
            return CFWaterState.Dry;

        if (walker is { WalkOnWater: true } or { GearWaterWalking: true })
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
        var needsAir = NeedsAir(uid, walker);
        if (state == CFWaterState.Submerged && needsAir)
            _popup.PopupEntity(Loc.GetString("cf-water-hold-breath"), uid, uid, PopupType.MediumCaution);
        else if (walker.Water == CFWaterState.Submerged && needsAir)
            _popup.PopupEntity(Loc.GetString("cf-water-surface"), uid, uid);

        walker.Water = state;
        if (state is CFWaterState.Swimming or CFWaterState.Submerged)
            EntityManager.System<Content.Shared.CF.Surfaces.CFWetSystem>().Soak(uid);

        walker.AirUntil = default;
        walker.ExertedUntil = default;
        if (state == CFWaterState.Submerged && needsAir)
            Refill(uid, walker);
    }

    public bool NeedsAir(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        if (walker.WaterBreathing || walker.GearWaterBreathing || walker.WearingDivingArmor || walker.SuppliedUntil > _timing.CurTime)
            return false;

        return !TryComp(uid, out CFTraitComponent? traits)
            || !(traits.HasTrait("Aquatic") || traits.HasTrait("Amphibious") || traits.HasTrait("Construct")
                || traits.HasTrait("Undead") || traits.HasTrait("Incorporeal") || traits.HasTrait("Elemental"));
    }

    public void Refill(EntityUid uid, CFTerrainWalkerComponent walker)
    {
        if (CompOrNull<CFActiveStanceComponent>(uid) is { InFloodStance: true } stance)
        {
            walker.AirUntil = stance.FloodUntil;
            return;
        }

        var constitution = CompOrNull<CFAbilityScoreComponent>(uid)?.GetModifier(CFAbility.Constitution) ?? 0;
        var rounds = Math.Max(1, 5 + constitution) * walker.BreathMultiplier;
        walker.AirUntil = _timing.CurTime + CFBonusSystem.Round * rounds;
    }

    public void SpendBreath(EntityUid uid, bool exertion = false, bool speaking = false)
    {
        if (CompOrNull<CFActiveStanceComponent>(uid)?.InFloodStance == true)
        {
            if (speaking)
                _stances.Leave(uid);
            return;
        }

        if (!TryComp(uid, out CFTerrainWalkerComponent? walker) || walker.Water != CFWaterState.Submerged
            || walker.AirUntil <= _timing.CurTime || !NeedsAir(uid, walker))
            return;

        if (exertion)
        {
            if (walker.ExertedUntil > _timing.CurTime)
                return;
            walker.ExertedUntil = _timing.CurTime + CFBonusSystem.Round;
        }

        walker.AirUntil = speaking || walker.AirUntil - _timing.CurTime <= CFBonusSystem.Round
            ? _timing.CurTime
            : walker.AirUntil - CFBonusSystem.Round;
    }

    public static float MovementMultiplier(CFTerrainWalkerComponent walker, int landSpeed)
    {
        if (walker.Water == CFWaterState.Sprinting)
            return 1f;
        if (walker.Water == CFWaterState.Walking)
            return 0.5f;

        // Calm water grants a critical success to those without a swim Speed.
        if (walker.SwimResult is CFDegree.Failure or CFDegree.CriticalFailure)
            return 0f;

        var feet = walker.ActiveSwimFeet > 0 ? walker.ActiveSwimFeet : 10 + Math.Max(0, landSpeed / 20 - 1) * 5;
        if (walker.SwimResult == CFDegree.CriticalSuccess || walker.SwimResult == null && walker.ActiveSwimFeet == 0)
            feet += 5;
        return feet / (float) Math.Max(5, landSpeed);
    }
}
