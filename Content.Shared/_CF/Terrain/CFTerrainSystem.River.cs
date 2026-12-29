using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared.CF.Terrain;

/// <summary>One Stride of river on each pulse. The mist protects the caster for the whole round.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFRiverStrideComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan Until;
    public float RemainingTiles;
    public readonly HashSet<Vector2i> Crossed = new();
}

public sealed partial class CFRiverStrideEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } caster)
            entities.System<CFTerrainSystem>().BeginRiverStride(caster);
    }
}

public sealed partial class CFTerrainSystem
{
    private static readonly EntProtoId RiverTrail = "CFFillRiverTrail";

    public bool RiverMist(EntityUid uid)
    {
        return TryComp(uid, out CFRiverStrideComponent? river) && river.Until > _timing.CurTime;
    }

    public void BeginRiverStride(EntityUid uid)
    {
        if (!_net.IsServer || !TryComp(uid, out CFCombatantComponent? combat))
            return;

        var feet = combat.SpeedFeet;
        if (_flight.FlyFeet(uid, combat) > 0 && _flight.CanFly(uid) && _flight.OverGap(uid, Transform(uid)))
            feet = _flight.FlyFeet(uid, combat);
        else if (TryComp(uid, out CFTerrainWalkerComponent? swimmer)
            && swimmer.Water is CFWaterState.Swimming or CFWaterState.Submerged)
            feet = swimmer.ActiveSwimFeet;

        var river = EnsureComp<CFRiverStrideComponent>(uid);
        river.Until = _timing.CurTime + CFBonusSystem.Round;
        var bonus = EntityManager.System<CFBonusSystem>().Total(uid, CFBonusStat.Speed);
        river.RemainingTiles = feet > 0 ? (feet + bonus) / (float) CFMelee.FeetPerTile : 0;
        river.Crossed.Clear();
        Dirty(uid, river);
    }

    [SubscribeLocalEvent]
    private void OnRiverMove(Entity<CFRiverStrideComponent> ent, ref MoveEvent args)
    {
        var river = ent.Comp;
        if (!_net.IsServer || args.OnlyRotation || river.RemainingTiles <= 0 || !RiverMist(ent.Owner))
            return;

        var distance = Vector2.Distance(args.NewPosition.Position, args.OldPosition.Position);
        if (args.ParentChanged || distance > 1.5f || Transform(ent.Owner).GridUid is not { } gridUid
            || !TryComp(gridUid, out MapGridComponent? grid))
        {
            river.RemainingTiles = 0;
            return;
        }

        river.RemainingTiles -= distance;
        var tile = _map.TileIndicesFor(gridUid, grid, args.OldPosition);
        if (tile == _map.TileIndicesFor(gridUid, grid, args.NewPosition) || !river.Crossed.Add(tile))
            return;

        var fill = SpawnAtPosition(RiverTrail, _map.GridTileToLocal(gridUid, grid, tile));
        Comp<TimedDespawnComponent>(fill).Lifetime = (float) (river.Until - _timing.CurTime).TotalSeconds;
    }
}
