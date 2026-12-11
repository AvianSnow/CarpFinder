// Ported from CrystallEdge's z-level system (https://github.com/crystallpunk-14/crystall-edge),
// with permission from eshhhed. CrystallEdge sublicenses it under the MIT License.
// CarpFinder changes: CF names and namespaces, and whatever each file's comments say. Here: every level is
// settled as it is combined (CFZLevelSettleSystem), and a level with no air of its own takes the others'.

using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.ZLevels.Core;
using Content.Server.CF.ZLevels.Mapping;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Server.GameObjects;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server.CF.ZLevels.Mapping.Commands;

[AdminCommand(AdminFlags.Server | AdminFlags.Mapping)]
public sealed partial class CFCombineZNetworkCommand : LocalizedEntityCommands
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private CFZLevelsSystem _zLevels = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private CFZLevelSettleSystem _settle = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;

    public override string Command => "cf_znetwork_combine";
    public override string Description => "Connects maps, ground first, into a network of z-levels. Each level becomes a map holding grids, every grid on it that is not an airship is anchored so ships cannot shove it, and every grid is filled with air. Does not work if one of the maps is already in a z-level network";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return CompletionResult.FromHintOptions(CompletionHelper.MapIds(_entities), "Map Id in order from ground to sky");
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 1)
        {
            shell.WriteError("Not enough maps to form a network of levels");
            return;
        }

        List<MapId> maps = new();
        foreach (var arg in args)
        {
            if (!int.TryParse(arg, out var mapIdInt))
            {
                shell.WriteError($"Cannot parse `{arg}` into mapId");
                return;
            }

            var mapId = new MapId(mapIdInt);

            if (mapId == MapId.Nullspace)
            {
                shell.WriteError($"Cannot parse NullSpace");
                return;
            }

            if (!_map.MapExists(mapId))
            {
                shell.WriteError($"Map {mapId} dont exist");
                return;
            }

            if (maps.Contains(mapId))
            {
                shell.WriteError($"Duplication maps: {mapId}");
                return;
            }

            maps.Add(mapId);
        }

        // CarpFinder: a level with no breathable air of its own takes the first level's that has some.
        MapAtmosphereComponent? air = null;
        foreach (var mapId in maps)
        {
            if (_entities.TryGetComponent(_map.GetMap(mapId), out MapAtmosphereComponent? mapAir) && !mapAir.Space)
            {
                air = mapAir;
                break;
            }
        }

        foreach (var mapId in maps)
        {
            var mapUid = _map.GetMap(mapId);
            if (air != null && (!_entities.TryGetComponent(mapUid, out MapAtmosphereComponent? own) || own.Space))
            {
                _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(air.Mixture));
                shell.WriteLine($"Map {mapId} takes the air of the other levels.");
            }

            var (anchored, ungridded) = _settle.Settle(mapUid, fillAir: true, ungrid: true);
            if (ungridded)
                shell.WriteLine($"Map {mapId} was a grid itself: its tiles and everything on them are now a grid on the map.");
            shell.WriteLine($"Map {mapId}: {anchored} grid(s) anchored and filled with air.");
        }
        // CarpFinder end

        var network = _zLevels.CreateMapNetwork();
        _meta.SetEntityName(network, $"Combined zNetwork: {network.Owner.Id}");
        var counter = 0;
        Dictionary<EntityUid, int> dict = new();
        foreach (var findMap in maps)
        {
            dict.Add( _map.GetMap(findMap), counter);
            counter++;
        }

        var success = _zLevels.TryAddMapsIntoNetwork(network, dict);

        if (success)
            shell.WriteLine($"Created z-level network! Z-Network entity: {network}");
        else
            shell.WriteLine($"Created z-level network {network}, but something went wrong!");
    }
}
