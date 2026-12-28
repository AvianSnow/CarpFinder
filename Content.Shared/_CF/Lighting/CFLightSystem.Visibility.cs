using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Weather;
using Robust.Shared.Map.Components;

namespace Content.Shared.CF.Lighting;

public sealed partial class CFLightSystem
{
    [Dependency] private SharedWeatherSystem _weather = default!;

    /// <summary>
    /// Smoke in either creature's space, or enough rain or fog between them to interfere with sight.
    /// Keep these checks separate from light. Darkvision cannot see through smoke.
    /// </summary>
    public bool AirConceals(EntityUid observer, EntityUid target, bool targetedSpell = false)
    {
        if (observer == target || !HasComp<MobStateComponent>(observer) || PreciseSense(observer, target))
            return false;

        var senses = CompOrNull<CFSensesComponent>(observer);
        if (senses?.SeeThroughSmoke != true
            && (EntityManager.System<CFCenserSystem>().Conceals(observer, target)
                || SmokeAt(observer) || SmokeAt(target)))
            return true;

        // Storm Born bypasses only weather. A censer, ordinary smoke and dim light still apply.
        if (targetedSpell && CompOrNull<CFCombatOptionsComponent>(observer)?.StormBorn == true)
            return false;

        var from = _transform.GetMapCoordinates(observer);
        var to = _transform.GetMapCoordinates(target);
        if (from.MapId != to.MapId)
            return false;

        // CarpFinder uses 10 feet of mist or 30 feet of a downpour or blizzard.
        // Ordinary rain and light snow do not hinder targeting.
        var feet = (from.Position - to.Position).Length() * CFMelee.FeetPerTile;
        if (feet <= 10)
            return false;

        var rainOrFog = senses?.SeeThroughRain != true
            && (_weather.HasWeather(to.MapId, "CFWeatherMist")
                || feet > 30 && _weather.HasWeather(to.MapId, "CFWeatherStorm"));
        var heavySnow = feet > 30 && _weather.HasWeather(to.MapId, "CFWeatherSnowHeavy");
        return (rainOrFog || heavySnow) && (Exposed(observer) || Exposed(target));
    }

    private bool Exposed(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? mapGrid))
            return true;

        var tile = _maps.GetTileRef(grid, mapGrid, xform.Coordinates);
        return _weather.CanWeatherAffect((grid, mapGrid, null), tile);
    }

    private bool SmokeAt(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? mapGrid))
            return false;

        var tile = _maps.GetTileRef(grid, mapGrid, xform.Coordinates);
        var anchored = _maps.GetAnchoredEntities(grid, mapGrid, tile.GridIndices);
        while (anchored.MoveNext(out var entry))
        {
            // Foam also uses SmokeComponent for spreading, but never blocks sight.
            if (HasComp<SmokeComponent>(entry.Value) && _occluders.TryComp(entry.Value, out var occluder) && occluder.Enabled)
                return true;
        }

        return EntityManager.System<CFSurfaceReactionSystem>().GasConceals((grid, mapGrid), tile.GridIndices);
    }
}
