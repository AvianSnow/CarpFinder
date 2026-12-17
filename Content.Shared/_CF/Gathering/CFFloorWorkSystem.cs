using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.DoAfter;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Gathering;

/// <summary>
/// Breaking a floor with a tool, a stage at a time (<see cref="CFFloorBreakPrototype"/>): a hatchet or battle axe used
/// on a wooden floor, out of combat mode, leaves its planks after a few swings and a hole after a few more; a pick does
/// the same to roof tiles. Each swing is a short do-after, and it goes on swinging until the tile changes. A hole is
/// only opened onto floor on the level below; anywhere else the planks come up and leave what was under them.
/// The user's addition of 16 December 2026.
/// </summary>
public sealed partial class CFFloorWorkSystem : EntitySystem
{
    /// <summary>How long one swing at a floor takes.</summary>
    public static readonly TimeSpan SwingTime = TimeSpan.FromSeconds(1);

    [Dependency] private INetManager _net = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private CFToolWorkSystem _work = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<CFWorkToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target != null || !args.CanReach)
            return;

        if (_transform.GetGrid(args.ClickLocation) is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        var tile = _maps.CoordinatesToTile(gridUid, grid, args.ClickLocation);
        if (Rule((gridUid, grid), tile, ent) is not { } rule)
            return;

        args.Handled = true;
        if (Blocked((gridUid, grid), tile, rule))
        {
            _popup.PopupCoordinates(Loc.GetString("cf-floor-work-blocked"), args.ClickLocation, args.User);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, SwingTime, new CFFloorWorkDoAfterEvent(GetNetEntity(gridUid), tile),
            ent, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    [SubscribeLocalEvent]
    private void OnDoAfter(Entity<CFWorkToolComponent> ent, ref CFFloorWorkDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;

        // The tile is the server's to change.
        if (_net.IsClient)
            return;

        // On to the next swing until the tile changes: the next stage is asked for with another click.
        args.Repeat = Swing(GetEntity(args.Grid), args.GridTile, ent, args.User) == CFFloorSwing.Counted;
    }

    /// <summary>A tile that changed for any reason starts over.</summary>
    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (!TryComp(args.Entity.Owner, out CFFloorWorkComponent? work) || work.Progress.Count == 0)
            return;

        foreach (var change in args.Changes)
        {
            work.Progress.Remove(change.GridIndices);
        }
    }

    /// <summary>
    /// One swing of <paramref name="tool"/> at a floor tile. The last swing of a stage changes the tile.
    /// Server only: a client is told nothing happened.
    /// </summary>
    public CFFloorSwing Swing(EntityUid gridUid, Vector2i tile, EntityUid tool, EntityUid? user = null)
    {
        if (_net.IsClient || !TryComp(gridUid, out MapGridComponent? grid))
            return CFFloorSwing.Nothing;

        if (Rule((gridUid, grid), tile, tool) is not { } rule || Blocked((gridUid, grid), tile, rule))
            return CFFloorSwing.Nothing;

        if (CompOrNull<MeleeWeaponComponent>(tool)?.HitSound is { } sound)
            _audio.PlayPvs(sound, _maps.GridTileToLocal(gridUid, grid, tile), sound.Params.WithVariation(0.05f));

        var work = EnsureComp<CFFloorWorkComponent>(gridUid);
        var swings = work.Progress.GetValueOrDefault(tile) + 1;
        if (swings < rule.Hits)
        {
            work.Progress[tile] = swings;
            return CFFloorSwing.Counted;
        }

        work.Progress.Remove(tile);
        var def = (ContentTileDefinition) _tiles[_maps.GetTileRef(gridUid, grid, tile).Tile.TypeId];
        var into = rule.Into ?? (HoleAllowed(gridUid, tile) ? null : def.BaseTurf);
        _maps.SetTile(gridUid, grid, tile, into is { } id ? new Tile(_tiles[id.Id].TileId) : Tile.Empty);
        return CFFloorSwing.Broke;
    }

    /// <summary>
    /// Whether a hole may be opened in this tile: its map has a level below, and at the same place there is open floor.
    /// Never onto the earth, the void or the open sky under an island, never onto the top of a wall, and never in a
    /// planet's ground, which grows its own tiles back and lets nothing fall but where a site dug.
    /// </summary>
    public bool HoleAllowed(EntityUid gridUid, Vector2i tile)
    {
        if (!TryComp(gridUid, out MapGridComponent? grid) || HasComp<BiomeComponent>(gridUid) ||
            Transform(gridUid).MapUid is not { } map || !_zLevels.TryMapDown((map, null), out var below))
        {
            return false;
        }

        var world = _maps.GridTileToWorldPos(gridUid, grid, tile);
        if (!_maps.TryFindGridAt(below.Owner, world, out var lowerUid, out var lower))
            return false;

        // A grid is found wherever its chunks reach, floor or not.
        var under = _maps.GetTileRef(lowerUid, lower, _maps.WorldToTile(lowerUid, lower, world));
        return !under.Tile.IsEmpty && !_turf.IsTileBlocked(under, CollisionGroup.Impassable);
    }

    /// <summary>The rule by which this tool breaks this tile, if it does: one that names the tile first, then one for what it is laid on.</summary>
    private CFFloorBreakPrototype? Rule(Entity<MapGridComponent> grid, Vector2i tile, EntityUid tool)
    {
        var tileRef = _maps.GetTileRef(grid, grid.Comp, tile);
        if (tileRef.Tile.IsEmpty)
            return null;

        var def = (ContentTileDefinition) _tiles[tileRef.Tile.TypeId];
        CFFloorBreakPrototype? onBase = null;
        foreach (var rule in ProtoMan.EnumeratePrototypes<CFFloorBreakPrototype>())
        {
            if (!_work.Does(tool, rule.Kind))
                continue;

            if (rule.Tiles.Contains(def.ID))
                return rule;

            if (rule.OnBase is { } laidOn && def.BaseTurf == laidOn && (onBase == null || string.CompareOrdinal(rule.ID, onBase.ID) < 0))
                onBase = rule;
        }

        return onBase;
    }

    /// <summary>
    /// A tile that holds a stair, a slope or a ladder is never broken. One that would become a hole is not broken either
    /// while anything is fixed to it, a wall or a table: it has to be taken away first.
    /// </summary>
    private bool Blocked(Entity<MapGridComponent> grid, Vector2i tile, CFFloorBreakPrototype rule)
    {
        var opens = rule.Into == null;
        var anchored = _maps.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<CFZLevelHighGroundComponent>(uid.Value) || HasComp<CFLadderComponent>(uid.Value))
                return true;

            if (opens && !HasComp<PuddleComponent>(uid.Value))
                return true;
        }

        return false;
    }
}

/// <summary>What a swing at a floor did.</summary>
public enum CFFloorSwing : byte
{
    /// <summary>The tool does not break this tile, or something on it forbids it.</summary>
    Nothing,

    /// <summary>The swing counted, and the tile takes more.</summary>
    Counted,

    /// <summary>The tile changed.</summary>
    Broke,
}

[Serializable, NetSerializable]
public sealed partial class CFFloorWorkDoAfterEvent : DoAfterEvent
{
    public NetEntity Grid;
    public Vector2i GridTile;

    public CFFloorWorkDoAfterEvent(NetEntity grid, Vector2i gridTile)
    {
        Grid = grid;
        GridTile = gridTile;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }

    public override bool IsDuplicate(DoAfterEvent other)
    {
        return other is CFFloorWorkDoAfterEvent floor && Grid == floor.Grid && GridTile == floor.GridTile;
    }
}
