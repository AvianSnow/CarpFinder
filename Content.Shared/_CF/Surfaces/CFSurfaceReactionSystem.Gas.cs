using System.Linq;
using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// Gases over the floor (<see cref="CFSurfaceGasPrototype"/>). Fire boils water into steam and flashes through a toxic
/// cloud, cold turns a gas back into liquid, and wind blows it away.
/// </summary>
public sealed partial class CFSurfaceReactionSystem
{
    /// <summary>The most water one touch of fire boils off a tile. Deeper pools take more fire.</summary>
    private const float MostBoiled = 15f;

    /// <summary>How many tiles one flash runs through.</summary>
    private const int MostFlashed = 100;

    private static readonly TimeSpan GasEvery = TimeSpan.FromSeconds(0.5);
    private static readonly SoundSpecifier SteamSound = new SoundPathSpecifier("/Audio/Effects/sizzle.ogg", AudioParams.Default.WithVolume(-6f).WithVariation(0.1f));
    private static readonly SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/Effects/smoke.ogg", AudioParams.Default.WithVolume(-4f).WithVariation(0.1f));

    [Dependency] private CFBreathGasSystem _breaths = default!;
    [Dependency] private CFWetSystem _wet = default!;
    [Dependency] private CFSurfaceLiquidSystem _liquids = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private TimeSpan _nextGas;

    /// <summary>Lets out gas on a tile. More of the same gas only makes it last.</summary>
    public void Release(Entity<MapGridComponent> grid, Vector2i tile, ProtoId<CFSurfaceGasPrototype> gas)
    {
        if (!_net.IsServer || !_maps.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return;

        var proto = _prototypes.Index(gas);
        var until = _timing.CurTime + TimeSpan.FromSeconds(proto.Seconds);
        foreach (var other in Gases(grid, tile))
        {
            if (other.Comp.Gas == gas)
            {
                other.Comp.Until = until;
                return;
            }

            if (!Cancels(proto, other.Comp.Gas))
                continue;

            Remove(other, tile);
            return;
        }

        var uid = SpawnAttachedTo(proto.Entity, _maps.GridTileToLocal(grid, grid.Comp, tile));
        var comp = EnsureComp<CFGasTileComponent>(uid);
        comp.Gas = gas;
        comp.Until = until;
        if (HasComp<CFBreathCloudTileComponent>(uid))
            _appearance.SetData(uid, CFBreathCloudVisuals.Density, CFBreathGasSystem.Levels);
    }

    /// <summary>Lets out a burst of gas round a point, as far as it can go without crossing a wall.</summary>
    public void ReleaseAround(EntityCoordinates at, ProtoId<CFSurfaceGasPrototype> gas, int feet)
    {
        if (!_net.IsServer || !TryTile(at, out var grid, out var center))
            return;

        _audio.PlayPvs(SmokeSound, _maps.GridTileToLocal(grid, grid.Comp, center));
        var local = ((Vector2) center + new Vector2(0.5f, 0.5f)) * grid.Comp.TileSize;
        var area = CFAreaGrid.Collect(CFAreaShape.Burst, feet, local, local, grid.Comp.TileSize, true);
        area.Add(center);
        foreach (var tile in _fills.Reach(grid, center, area, needsFloor: true))
        {
            Release(grid, tile, gas);
        }
    }

    /// <summary>Whether there is gas that conceals on the tile a creature stands on.</summary>
    public bool GasConceals(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return Gases(grid, tile).Any(gas => _prototypes.Index(gas.Comp.Gas).Conceals);
    }

    /// <summary>Whether magical darkness lies on this spot, and with <paramref name="deep"/>, darkness that foils darkvision.</summary>
    public bool IsDarkened(EntityCoordinates at, bool deep = false)
    {
        if (!TryTile(at, out var grid, out var tile))
            return false;

        // Asked for every look at a creature, so it makes no list.
        var anchored = _maps.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp(uid, out CFGasTileComponent? gas)
                && _prototypes.Index(gas.Gas) is { Darkens: true } proto
                && (!deep || proto.FoilsDarkvision))
                return true;
        }

        return false;
    }

    /// <summary>Wind over a tile: flames on the floor go out and gas is gone.</summary>
    public void Blow(Entity<MapGridComponent> grid, Vector2i tile)
    {
        PutOut(grid, tile);
        foreach (var gas in Gases(grid, tile))
        {
            Remove(gas, tile);
        }
    }

    private List<Entity<CFGasTileComponent>> Gases(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var gases = new List<Entity<CFGasTileComponent>>();
        var anchored = _maps.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp(uid, out CFGasTileComponent? gas)
                && !TerminatingOrDeleted(uid.Value)
                && !EntityManager.IsQueuedForDeletion(uid.Value)
                && (gas.Cloud is not { } cloud || _breaths.IsThick(cloud, tile)))
            {
                gases.Add((uid.Value, gas));
            }
        }

        return gases;
    }

    private bool Cancels(CFSurfaceGasPrototype gas, ProtoId<CFSurfaceGasPrototype> other)
    {
        return gas.Clears.Contains(other) || _prototypes.Index(other).Clears.Contains(gas.ID);
    }

    private void Remove(Entity<CFGasTileComponent> gas, Vector2i tile)
    {
        if (gas.Comp.Cloud is { } cloud)
            _breaths.ClearTile(cloud, tile);
        else
            Del(gas);
    }

    /// <summary>Water on a tile hisses off as steam.</summary>
    private void Boil(Entity<MapGridComponent> grid, Vector2i tile, EntityUid puddle)
    {
        if (!TrySolution(puddle, out _, out var solution))
            return;

        foreach (var quantity in solution.Contents.ToArray())
        {
            if (quantity.Quantity.Float() < LeastUnits
                || !_prototypes.TryIndex<CFSurfaceLiquidPrototype>(quantity.Reagent.Prototype, out var liquid)
                || liquid.BoilsInto is not { } gas)
            {
                continue;
            }

            _audio.PlayPvs(SteamSound, _maps.GridTileToLocal(grid, grid.Comp, tile));
            _liquids.Drain(puddle, liquid.ID, FixedPoint2.New(MostBoiled));
            Release(grid, tile, gas);
            return;
        }
    }

    /// <summary>Cold turns the gas on a tile into its liquid, which joins the puddle there.</summary>
    private void Condense(Entity<MapGridComponent> grid, Vector2i tile)
    {
        foreach (var gas in Gases(grid, tile))
        {
            var proto = _prototypes.Index(gas.Comp.Gas);
            if (proto.Reagent is not { } reagent)
                continue;

            Remove(gas, tile);
            _puddles.TrySpillAt(_maps.GridTileToLocal(grid, grid.Comp, tile), new Solution(reagent, FixedPoint2.New(proto.Units)), out _, sound: false);
        }
    }

    /// <summary>Fire runs through a cloud that burns, all of it that touches. Each creature in it saves once.</summary>
    private void Flash(Entity<MapGridComponent> grid, Vector2i start, EntityUid? cause)
    {
        CFSurfaceBlast? flash = null;
        var burnt = new List<Vector2i>();
        var gases = new List<(Entity<CFGasTileComponent> Gas, Vector2i Tile)>();
        var seen = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (burnt.Count < MostFlashed && queue.TryDequeue(out var tile))
        {
            var burns = false;
            foreach (var gas in Gases(grid, tile))
            {
                if (_prototypes.Index(gas.Comp.Gas).Flash is not { } found)
                    continue;

                flash ??= found;
                burns = true;
                gases.Add((gas, tile));
            }

            if (!burns)
                continue;

            burnt.Add(tile);
            foreach (var side in Sides)
            {
                if (seen.Add(tile + side))
                    queue.Enqueue(tile + side);
            }
        }

        if (flash == null)
            return;

        // The gas first, so that nothing below sets it off again. A breath burns away whole.
        foreach (var (gas, tile) in gases)
        {
            if (gas.Comp.Cloud is { } cloud)
                _breaths.BurnAway(cloud);
            else
                Remove(gas, tile);
        }

        var caught = new HashSet<EntityUid>();
        foreach (var tile in burnt)
        {
            SpawnAttachedTo(flash.Effect, _maps.GridTileToLocal(grid, grid.Comp, tile));
            caught.UnionWith(Standing(grid, tile, flying: true));
        }

        _audio.PlayPvs(BlastSound, _maps.GridTileToLocal(grid, grid.Comp, start));
        foreach (var creature in caught)
        {
            if (!TerminatingOrDeleted(creature) && !_conditions.IsImmuneToTraits(creature, flash.Traits))
                Damage(creature, flash.Damage, CFEffectSystem.Roll(_random, flash.Dice, flash.Die, 0, false), flash.Save, flash.Traits, cause);
        }

        foreach (var tile in burnt)
        {
            Touch(grid, tile, flash.Damage, cause);
        }
    }

    private void UpdateGases(TimeSpan now)
    {
        if (now < _nextGas)
            return;

        _nextGas = now + GasEvery;

        // Gathered first: a flash or two gases meeting deletes some of them.
        var all = new List<Entity<CFGasTileComponent>>();
        var query = EntityQueryEnumerator<CFGasTileComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            all.Add((uid, comp));
        }

        foreach (var gas in all)
        {
            if (TerminatingOrDeleted(gas) || EntityManager.IsQueuedForDeletion(gas))
                continue;

            if (gas.Comp.Cloud == null && now >= gas.Comp.Until)
            {
                Del(gas);
                continue;
            }

            if (!TryTile(Transform(gas).Coordinates, out var grid, out var tile)
                || gas.Comp.Cloud is { } cloud && !_breaths.IsThick(cloud, tile))
            {
                continue;
            }

            var proto = _prototypes.Index(gas.Comp.Gas);
            if (proto.Flash != null && TryFire(grid, tile, out var fire))
            {
                Flash(grid, tile, fire.Comp.Cause);
                continue;
            }

            if (proto.Soaks)
            {
                foreach (var creature in Standing(grid, tile, flying: true))
                {
                    _wet.Soak(creature);
                }
            }

            foreach (var other in Gases(grid, tile))
            {
                if (!proto.Clears.Contains(other.Comp.Gas))
                    continue;

                Remove(other, tile);
                Remove(gas, tile);
                break;
            }
        }
    }
}
