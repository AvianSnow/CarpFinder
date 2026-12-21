/*
 * This file is sublicensed under MIT License
 * https://github.com/space-wizards/space-station-14/blob/master/LICENSE.TXT
 * Adapted from Monolith's CrystallEdge pilot/transit code, eris-pzn2:
 * Content.Server/_CE/ZLevels/Core/CEZLevelsSystem.PilotControl.cs and CEZLevelsSystem.Transit.cs.
 * Each linked deck crosses its own gap. The grid network keeps their motion together.
 */

using Content.Server.Shuttles.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Gravity;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server.CF.Airship;

public sealed partial class CFAirshipHelmSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    private const float PilotVerticalAcceleration = 0.75f;
    private const float PilotVerticalSpeed = 0.5f;

    private readonly Dictionary<EntityUid, (EntityUid Console, int Direction)> _verticalInputs = new();
    private readonly Dictionary<EntityUid, int> _verticalInputByShip = new();
    private readonly List<EntityUid> _staleVerticalInputs = new();

    private readonly HashSet<EntityUid> _advancedDecks = new();

    private void OnVerticalInput(Entity<ShuttleConsoleComponent> ent, ref CFAirshipVerticalInputMessage args)
    {
        SetPilotVerticalInput(args.Actor, ent.Owner, args.Direction, args.Pressed);
    }

    /// <summary>Sets held vertical input for a pilot at one of their ship's consoles.</summary>
    public bool SetPilotVerticalInput(EntityUid actor, EntityUid console, int direction, bool pressed)
    {
        if (actor == EntityUid.Invalid || direction is not (-1 or 1) ||
            !TryComp<PilotComponent>(actor, out var pilot) || pilot.Console != console)
        {
            return false;
        }

        if (pressed)
            _verticalInputs[actor] = (console, direction);
        else if (_verticalInputs.TryGetValue(actor, out var current) && current.Console == console)
            _verticalInputs.Remove(actor);

        return true;
    }

    private void UpdatePilotVerticalFlight(float frameTime)
    {
        _verticalInputByShip.Clear();
        _staleVerticalInputs.Clear();

        foreach (var (actor, input) in _verticalInputs)
        {
            if (TerminatingOrDeleted(actor) || TerminatingOrDeleted(input.Console) ||
                !TryComp<PilotComponent>(actor, out var pilot) || pilot.Console != input.Console ||
                Transform(input.Console).GridUid is not { } ship)
            {
                _staleVerticalInputs.Add(actor);
                continue;
            }

            _verticalInputByShip[ship] = Math.Clamp(_verticalInputByShip.GetValueOrDefault(ship) + input.Direction, -1, 1);
        }

        foreach (var actor in _staleVerticalInputs)
            _verticalInputs.Remove(actor);

        foreach (var (ship, input) in _verticalInputByShip)
        {
            if (input == 0 || HasComp<CFAirshipClimbComponent>(ship) || !CanPilotClimb(ship, input))
                continue;

            EnterTransit(ship, input);
        }

        _advancedDecks.Clear();
        var query = EntityQueryEnumerator<CFAirshipClimbComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var ship, out var climb, out _, out var xform))
        {
            if (!climb.PilotControlled || !_advancedDecks.Add(ship))
                continue;

            if (xform.MapUid is not { } transitMap || !HasComp<CFZTransitMapComponent>(transitMap))
            {
                RemCompDeferred<CFAirshipClimbComponent>(ship);
                continue;
            }

            // Use current membership on every tick. When a connector breaks, the separated
            // decks still have their own progress and can settle without the old pilot.
            var group = _levels.TryGetGridNetwork(ship, out var network) ? network.Comp.Grids : null;
            var input = _verticalInputByShip.GetValueOrDefault(ship);
            if (group != null)
            {
                input = 0;
                foreach (var member in group)
                {
                    _advancedDecks.Add(member);
                    input += _verticalInputByShip.GetValueOrDefault(member);
                }
                input = Math.Sign(input);
            }

            var target = input != 0 ? input : climb.Progress >= 0.5f ? 1 : -1;
            var maxDelta = PilotVerticalAcceleration * frameTime;
            var speed = climb.VerticalSpeed + Math.Clamp(target * PilotVerticalSpeed - climb.VerticalSpeed, -maxDelta, maxDelta);
            var progress = climb.Progress + speed * frameTime;
            if (progress >= 1f || progress <= 0f)
            {
                var step = progress >= 1f ? 1 : -1;
                if (!TryExitTransit(ship, step > 0))
                {
                    progress = step > 0 ? 0.999f : 0.001f;
                    speed = 0f;
                }
                else if (input == step && CanPilotTransitEnter(ship, step))
                {
                    EnterTransit(ship, step);
                    progress -= step;
                }
                else
                {
                    foreach (var member in FlightDecks(ship))
                        RemCompDeferred<CFAirshipClimbComponent>(member);
                    continue;
                }
            }

            if (group == null)
                UpdateDeck(ship, climb, target, progress, speed);
            else
            {
                foreach (var member in group)
                {
                    if (TryComp(member, out CFAirshipClimbComponent? deck))
                        UpdateDeck(member, deck, target, progress, speed);
                }
            }
        }
    }

    private void UpdateDeck(EntityUid grid, CFAirshipClimbComponent climb, int direction, float progress, float speed)
    {
        climb.Offset = direction;
        climb.Progress = Math.Clamp(progress, 0f, 1f);
        climb.VerticalSpeed = speed;
        Dirty(grid, climb);
    }

    private IEnumerable<EntityUid> FlightDecks(EntityUid ship)
    {
        if (!_levels.TryGetGridNetwork(ship, out var network))
        {
            yield return ship;
            yield break;
        }

        foreach (var member in network.Comp.Grids)
            yield return member;
    }

    private bool CanPilotClimb(EntityUid ship, int direction)
    {
        if (!TryComp<ShuttleComponent>(ship, out var shuttle) || Jumping(ship) || IsDocked(ship) ||
            !TryComp<GravityComponent>(ship, out var gravity) || !gravity.Enabled ||
            Transform(ship).MapUid is not { } map || !HasComp<CFZMapComponent>(map) ||
            !TryComp<MapGridComponent>(ship, out var grid))
        {
            return false;
        }

        // A ship landed on a planet is made static by SetDown; pilot lift is its takeoff control.
        if (!shuttle.Enabled && !IsLanded(map))
            return false;

        return ClimbRefusal((ship, grid), map, direction) == null;
    }

    private void EnterTransit(EntityUid ship, int direction)
    {
        // Resolve every destination before moving the first deck.
        var plans = new List<(EntityUid Grid, EntityUid Lower, EntityUid Upper)>();
        foreach (var member in FlightDecks(ship))
        {
            if (Transform(member).MapUid is not { } current ||
                !_levels.TryMapOffset(current, direction, out var next))
                return;

            plans.Add(direction > 0 ? (member, current, next.Owner) : (member, next.Owner, current));
        }

        foreach (var (grid, lower, upper) in plans)
        {
            var climb = EnsureComp<CFAirshipClimbComponent>(grid);
            climb.PilotControlled = true;
            climb.Duration = TimeSpan.Zero;
            climb.Helm = FindHelm(grid);
            UpdateDeck(grid, climb, direction, direction > 0 ? 0f : 1f, 0f);
            EnterGap(grid, lower, upper);
        }
    }

    private void EnterGap(EntityUid ship, EntityUid lower, EntityUid upper)
    {
        var transitMap = _maps.CreateMap(out _);
        var transit = AddComp<CFZTransitMapComponent>(transitMap);
        transit.LowerMap = lower;
        transit.UpperMap = upper;
        transit.PrimaryGrid = ship;
        Dirty(transitMap, transit);

        if (_levels.TryGetMapNetwork(lower, out var network))
            EntityManager.AddComponents(transitMap, network.Comp.Components, removeExisting: false);

        // Temporary maps created by MapSystem are space by default. Give the gap the breathable atmosphere of
        // either adjacent level so the exposed deck remains safe while the ship crosses it.
        if (TryComp<MapAtmosphereComponent>(lower, out var lowerAir) && !lowerAir.Space)
            _atmosphere.SetMapAtmosphere(transitMap, false, new GasMixture(lowerAir.Mixture));
        else if (TryComp<MapAtmosphereComponent>(upper, out var upperAir) && !upperAir.Space)
            _atmosphere.SetMapAtmosphere(transitMap, false, new GasMixture(upperAir.Mixture));
        else if (TryComp<MapAtmosphereComponent>(lower, out lowerAir))
            _atmosphere.SetMapAtmosphere(transitMap, lowerAir.Space, new GasMixture(lowerAir.Mixture));
        else if (TryComp<MapAtmosphereComponent>(upper, out upperAir))
            _atmosphere.SetMapAtmosphere(transitMap, upperAir.Space, new GasMixture(upperAir.Mixture));

        MoveGridToMap(ship, transitMap);
        if (TryComp<ShuttleComponent>(ship, out var shuttle))
            shuttle.Enabled = true;
    }

    private bool TryExitTransit(EntityUid ship, bool up)
    {
        var plans = new List<(EntityUid Grid, EntityUid Gap, EntityUid Target)>();
        foreach (var member in FlightDecks(ship))
        {
            if (!TryComp(member, out MapGridComponent? grid) || Transform(member).MapUid is not { } gap ||
                !TryComp(gap, out CFZTransitMapComponent? layer) || layer.PrimaryGrid != member)
                return false;

            var target = up ? layer.UpperMap : layer.LowerMap;
            if (TerminatingOrDeleted(target) || !HasComp<MapComponent>(target) ||
                Blocked((member, grid), target) ||
                !up && IsLanded(target) && GroundRefusal((member, grid), target) != null ||
                !up && IsOutsideWorld((member, grid), layer.UpperMap))
                return false;

            plans.Add((member, gap, target));
        }

        foreach (var (member, gap, target) in plans)
        {
            MoveGridToMap(member, target);
            SetDown(member);
            _consoles.RefreshShuttleConsoles(member);
            RemoveGap(gap);
        }

        return true;
    }

    private void RemoveGap(EntityUid transitMap)
    {
        if (!TerminatingOrDeleted(transitMap) && TryComp<MapComponent>(transitMap, out var map))
            _maps.DeleteMap(map.MapId);
    }

    private void MoveGridToMap(EntityUid ship, EntityUid map)
    {
        if (!TryComp<MapComponent>(map, out var mapComp))
            return;

        var worldPosition = _transform.GetWorldPosition(ship);
        var worldRotation = _transform.GetWorldRotation(ship);
        TryComp(ship, out PhysicsComponent? body);
        var velocity = body?.LinearVelocity ?? default;
        var spin = body?.AngularVelocity ?? 0f;
        _transform.SetMapCoordinates(ship, new MapCoordinates(worldPosition, mapComp.MapId));
        _transform.SetWorldRotation(ship, worldRotation);
        if (body != null && body.BodyType == Robust.Shared.Physics.BodyType.Dynamic)
        {
            _physics.SetLinearVelocity(ship, velocity, body: body);
            _physics.SetAngularVelocity(ship, spin, body: body);
        }
        _levels.ResyncChildren(ship);
    }

    private bool CanPilotTransitEnter(EntityUid ship, int direction)
    {
        if (Transform(ship).MapUid is not { } map)
            return false;

        if (!TryComp<MapGridComponent>(ship, out var grid))
            return false;

        return ClimbRefusal((ship, grid), map, direction) == null;
    }

    private EntityUid? FindHelm(EntityUid ship)
    {
        var query = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var console, out _, out var xform))
        {
            if (xform.GridUid == ship)
                return console;
        }

        return null;
    }

    private void OnPilotClimbShutdown(Entity<CFAirshipClimbComponent> ent)
    {
        if (!ent.Comp.PilotControlled)
            return;

        if (Transform(ent).MapUid is not { } map || !HasComp<CFZTransitMapComponent>(map))
            return;

        if (!TerminatingOrDeleted(ent))
        {
            TryExitTransit(ent.Owner, ent.Comp.Progress >= 0.5f);
            return;
        }

        RemoveGap(map);
    }
}
