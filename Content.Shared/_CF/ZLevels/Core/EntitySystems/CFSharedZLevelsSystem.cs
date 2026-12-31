// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say.

using Content.Shared.CF;
using System.Diagnostics.CodeAnalysis;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using JetBrains.Annotations;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.ZLevels.Core.EntitySystems;

public abstract partial class CFSharedZLevelsSystem : EntitySystem
{
    [Dependency] private INetManager _net = null!;
    [Dependency] private IGameTiming _timing = null!;

    [Dependency] private SharedGravitySystem _gravity = null!;
    [Dependency] private MovementSpeedModifierSystem _speed = null!;
    [Dependency] private SharedPhysicsSystem _physicsSystem = null!;
    [Dependency] private SharedTransformSystem _transform = null!;
    [Dependency] private SharedActionsSystem _actions = null!;
    [Dependency] private EntityLookupSystem _lookup = null!;
    [Dependency] private SharedMapSystem _map = null!;
    [Dependency] private SharedPopupSystem _popup = null!;

    [Dependency] protected EntityQuery<CFZPhysicsComponent> ZPhysicsQuery = default!;

    [Dependency] private EntityQuery<MapComponent> _mapQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _transformQuery = default!;

    [Dependency] private EntityQuery<CFZMapComponent> _zMapQuery = default!;
    [Dependency] private EntityQuery<GravityAffectedComponent> _gravityQuery = default!;
    [Dependency] private EntityQuery<MovementSpeedModifierComponent> _speedQuery = default!;
    [Dependency] private EntityQuery<CFZActiveComponent> _activeQuery = default!;
    [Dependency] private EntityQuery<CFZMapNetworkComponent> _zNetworkQuery = default!;
    [Dependency] private EntityQuery<CFZLevelHighGroundComponent> _zHighGroundQuery = default!;

    // CarpFinder: a planet's ground, whose empty tiles drop nothing into the level below unless dug on purpose.
    [Dependency] private EntityQuery<BiomeComponent> _biomeQuery = default!;

    // CarpFinder: the holes a site dug through a planet's ground on purpose, the only empty tiles there that are a way down.
    [Dependency] private EntityQuery<CFZLevelDugHolesComponent> _dugHolesQuery = default!;

    /// <summary>
    /// CarpFinder: whether this side steps the body's vertical physics. The server steps every body; the client only
    /// the ones it predicts (its own), and takes everyone else's height from the server.
    /// </summary>
    protected bool Simulated(EntityUid uid)
    {
        return _net.IsServer || _physicsQuery.TryComp(uid, out var physics) && physics.Predict;
    }

    /// <summary>
    /// CarpFinder: called after each body's step on the side that stepped it. The client marks it for drawing.
    /// </summary>
    protected virtual void OnHeightStepped(Entity<CFZPhysicsComponent> ent)
    {
    }
}
