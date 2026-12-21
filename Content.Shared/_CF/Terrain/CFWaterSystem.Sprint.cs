using System.Numerics;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Movement.Components;

namespace Content.Shared.CF.Terrain;

/// <summary>Track one straight run in grid coordinates so a moving ship cannot give a creature a run-up.</summary>
public sealed class CFWaterRun
{
    private EntityUid? _grid;
    private Vector2 _last;
    private Vector2 _direction;
    private float _runUp;
    private float _remaining;

    public bool Advance(EntityUid grid, Vector2 position, bool inWater, float stride)
    {
        var offset = position - _last;
        _last = position;
        var length = offset.Length();
        if (grid != _grid || length < 0.01f || length > 2f)
        {
            _grid = grid;
            _direction = default;
            _runUp = _remaining = 0;
            return false;
        }

        var heading = offset / length;
        if (Vector2.Dot(_direction, heading) < 0.99f)
        {
            _direction = heading;
            _runUp = _remaining = 0;
        }

        // Continuous movement has no separate Stride button. Count the last half-Stride
        // before the shoreline and allow at most another half-Stride on water.
        if (!inWater)
        {
            _runUp += length;
            _remaining = 0;
            return false;
        }

        if (_runUp >= stride / 2f && stride > 0)
            _remaining = stride / 2f;
        _runUp = 0;
        _remaining -= length;
        return _remaining >= 0;
    }
}

public sealed partial class CFWaterSystem
{
    public CFWaterState Sprint(EntityUid uid, CFTerrainWalkerComponent walker, CFCombatantComponent combat,
        TransformComponent transform, CFWaterState state, bool airborne)
    {
        if (!walker.WaterSprint && !walker.StudentOfWater)
            return state;

        if (airborne || transform.GridUid is not { } grid || transform.ParentUid != grid
            || state is not (CFWaterState.Dry or CFWaterState.Swimming)
            || CompOrNull<InputMoverComponent>(uid)?.HasDirectionalMovement != true
            || CFDefense.PermanentSkillRank(_prototypes, combat, "Athletics") < CFProficiencyRank.Master)
        {
            walker.Run = null;
            return state;
        }

        walker.Run ??= new CFWaterRun();
        return walker.Run.Advance(grid, transform.LocalPosition, state == CFWaterState.Swimming,
            combat.SpeedFeet / (float) CFMelee.FeetPerTile) ? CFWaterState.Sprinting : state;
    }
}
