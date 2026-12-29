using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Wall;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Ladder;

/// <summary>
/// Climbs walls for a while, with no hands: pushing into a wall that has open air beside it and floor on top goes up,
/// however many levels that is, and stepping off the top runs back down. The server puts an unseen grip, a ladder only
/// climbers can hold (<see cref="CFWallGripComponent"/>), on the wall being pushed into, so the way up is a ladder's.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CFWallClimberComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>The grip laid on a wall. Its ladder says how fast the climb is.</summary>
    [DataField]
    public EntProtoId Grip = "CFWallGrip";

    /// <summary>Server only: the worn item it comes from. Taking that off ends it.</summary>
    [ViewVariables]
    public EntityUid? Item;

    [ViewVariables]
    public bool Warned;

    /// <summary>Server only: the grips on the wall being climbed, from the ground up.</summary>
    [ViewVariables]
    public List<EntityUid> Grips = new();
}

/// <summary>A hold on a bare wall that only a creature climbing walls can take.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFWallGripComponent : Component;

public sealed partial class CFWallClimbSystem : EntitySystem
{
    private static readonly Vector2i[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<WallComponent> _walls = default!;

    public bool IsClimbing(EntityUid uid)
    {
        return CompOrNull<CFWallClimberComponent>(uid)?.Until > _timing.CurTime && !_mobs.IsIncapacitated(uid);
    }

    public void Give(EntityUid uid, float seconds, EntProtoId grip, EntityUid? item = null)
    {
        if (!_net.IsServer)
            return;

        var climber = EnsureComp<CFWallClimberComponent>(uid);
        climber.Until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        climber.Grip = grip;
        climber.Item = item;
        climber.Warned = false;
        Dirty(uid, climber);

        // A ladder with a Climb check is no trouble either.
        var options = EnsureComp<CFCombatOptionsComponent>(uid);
        if (options.ClimbSpeedUntil < climber.Until)
            options.ClimbSpeedUntil = climber.Until;
        Dirty(uid, options);
    }

    [SubscribeLocalEvent]
    private void OnGrip(Entity<CFWallGripComponent> ent, ref CFLadderGripAttemptEvent args)
    {
        if (!IsClimbing(args.Climber))
            args.Cancelled = true;
    }

    /// <summary>Whether a creature over an opening has a wall beside it one level down, and runs down that.</summary>
    public bool RunsDown(EntityUid uid)
    {
        return IsClimbing(uid)
            && Transform(uid).MapUid is { } map
            && _levels.TryMapDown((map, null), out var below)
            && WallBeside(below.Owner, _transform.GetWorldPosition(uid));
    }

    /// <summary>Whether a creature that has just come down did so along a wall.</summary>
    public bool CameDownAWall(EntityUid uid)
    {
        return IsClimbing(uid) && Transform(uid).MapUid is { } map && WallBeside(map, _transform.GetWorldPosition(uid));
    }

    private bool WallBeside(EntityUid map, Vector2 world)
    {
        if (!_maps.TryFindGridAt(map, world, out var gridUid, out var grid))
            return false;

        var tile = _maps.WorldToTile(gridUid, grid, world);
        foreach (var side in Sides)
        {
            if (HasWall(gridUid, grid, tile + side))
                return true;
        }

        return false;
    }

    /// <summary>A wall that can be climbed. The packed earth at a world's edge cannot.</summary>
    public bool HasWall(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_walls.HasComp(uid) && !HasComp<CFIndestructibleComponent>(uid))
                return true;
        }

        return false;
    }
}

/// <summary>The user climbs walls for a while (<see cref="CFWallClimberComponent"/>).</summary>
public sealed partial class CFWallClimbEffect : CFEffect
{
    [DataField]
    public float DurationSeconds = 60f;

    [DataField]
    public EntProtoId Grip = "CFWallGrip";

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        entities.System<CFWallClimbSystem>()
            .Give(args.User, DurationSeconds, Grip, CFWornMagicComponent.ItemOf(entities, args.Source));
    }
}
