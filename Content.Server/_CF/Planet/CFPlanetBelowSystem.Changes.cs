using System.Numerics;
using Content.Server.Construction.Components;
using Content.Shared.CF.Party;
using Content.Shared.Interaction.Events;
using Content.Shared.CF.Planet;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server.CF.Planet;

/// <summary>
/// Notes the regions of the planet below that players changed, which are then never taken away: a tile laid or broken
/// on any of the planet's own levels, something built there, or a thing a player carried set down there. The planet's
/// own building and taking away changes tiles and anchors things too, so nothing is noted in a region while it is
/// being built or taken away.
/// </summary>
public sealed partial class CFPlanetBelowSystem
{
    [SubscribeLocalEvent]
    private void OnPlanetTileChanged(ref TileChangedEvent args)
    {
        if (args.Changes.Length == 0 || TerminatingOrDeleted(args.Entity.Owner))
            return;

        var gridUid = args.Entity.Owner;
        if (Transform(gridUid).MapUid is not { } map || FindPlanet(map) is not { } planet)
            return;

        var matrix = _transform.GetWorldMatrix(gridUid);
        foreach (var change in args.Changes)
        {
            var world = Vector2.Transform((Vector2) change.GridIndices + new Vector2(0.5f, 0.5f), matrix);
            NoteChanged(planet, world);
        }
    }

    [SubscribeLocalEvent]
    private void OnPlanetAnchorChanged(ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored || args.Detaching || args.Reanchoring || !HasComp<ConstructionComponent>(args.Entity))
            return;

        if (args.Transform.MapUid is not { } map || FindPlanet(map) is not { } planet)
            return;

        NoteChanged(planet, _transform.GetWorldPosition(args.Transform));
    }

    [SubscribeLocalEvent]
    private void OnPlanetItemDropped(DroppedEvent args)
    {
        if (!HasComp<ActorComponent>(args.User) && !HasComp<CFPlayerCharacterComponent>(args.User))
            return;

        var xform = Transform(args.User);
        if (xform.MapUid is not { } map || FindPlanet(map) is not { } planet)
            return;

        NoteChanged(planet, _transform.GetWorldPosition(xform));
    }

    /// <summary>The planet whose own levels hold <paramref name="map"/>: its surface, a level above it, or the earth under it.</summary>
    private Entity<CFPlanetBelowComponent>? FindPlanet(EntityUid map)
    {
        var query = EntityQueryEnumerator<CFPlanetBelowComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Unloads)
                continue;

            if (comp.SurfaceMap == map || comp.LevelMaps.Contains(map) || comp.DeepMaps.Contains(map))
                return (uid, comp);
        }

        return null;
    }

    /// <summary>
    /// Notes the region under a world point as changed by players, when it is built and neither being built nor being
    /// taken away.
    /// </summary>
    public void NoteChanged(Entity<CFPlanetBelowComponent> ent, Vector2 world)
    {
        var comp = ent.Comp;
        var tile = new Vector2i((int) MathF.Floor(world.X), (int) MathF.Floor(world.Y));
        var region = CFPlanetRules.RegionOf(tile - comp.Centre, comp.RegionSize);
        if (!comp.Started.Contains(region) || comp.Changed.Contains(region))
            return;

        foreach (var job in comp.Queue)
        {
            if (job.Region == region)
                return;
        }

        foreach (var unload in comp.Unloading)
        {
            if (unload.Region == region)
                return;
        }

        comp.Changed.Add(region);
        comp.Idle.Remove(region);
    }
}
