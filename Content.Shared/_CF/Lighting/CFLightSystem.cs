using System.Numerics;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.GameTicking;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Lighting;

/// <summary>How bright a place is, as the rules count it.</summary>
public enum CFLightLevel : byte
{
    Darkness,
    Dim,
    Bright,
}

/// <summary>What the light does to how well one creature sees another.</summary>
public enum CFObscured : byte
{
    None,

    /// <summary>Dim light, to eyes with no low-light vision: a DC 5 flat check to target it.</summary>
    Concealed,

    /// <summary>Darkness, to eyes with no darkvision: a DC 11 flat check, and it attacks as an unseen creature.</summary>
    Hidden,
}

/// <summary>
/// Light and darkness. Nothing runs each tick: a place is worked out when something asks, from the map's ambient
/// light or its sun, roofs, and the point lights with a clear line to it, and kept for half a second.
/// The namespace is Lighting because <c>Content.Shared.Light</c> is stock's.
/// </summary>
public sealed partial class CFLightSystem : EntitySystem
{
    /// <summary>Check up to the same five floors that the z-level view can show.</summary>
    private const int MaxStoreys = 5;

    private readonly MapId[] _path = new MapId[MaxStoreys + 1];

    /// <summary>The share of a light's radius that is bright. The rest is dim, as a torch's 20 feet and 20 more.</summary>
    private const float BrightShare = 0.5f;

    /// <summary>The sun's level, from 0 at midnight, above which it is day. Below it the night sky gives dim light.</summary>
    private const double DayLevel = 0.3;

    /// <summary>
    /// The light a CarpFinder sky keeps at midnight (<see cref="LightCycleComponent.MinLightLevel"/>): moonlight, so a
    /// night outdoors, and a level drawn below at night, is dim and never black for eyes without darkvision. Stock's is
    /// 0. Daylight is clipped at 1.25 (<see cref="LightCycleComponent.ClipLight"/>), so this stays well under it.
    /// A guess to tune by eye.
    /// </summary>
    public const float Moonlight = 0.5f;

    /// <summary>
    /// Whether the cycle is in daylight at <paramref name="time"/>. Measured above its own night floor, so moonlight
    /// never counts as day.
    /// </summary>
    public static bool IsDaylight(LightCycleComponent cycle, float time) =>
        SharedLightCycleSystem.CalculateLightLevel(cycle, time) >= Math.Max(0f, cycle.MinLightLevel) + DayLevel;

    private const float BrightAmbient = 0.3f;
    private const float DimAmbient = 0.08f;

    /// <summary>A light weaker than this is a glow: dim light all the way in. Give a dim-only light <see cref="DimOnlyEnergy"/>.</summary>
    private const float BrightEnergy = 0.5f;

    public const float DimOnlyEnergy = 0.4f;

    private const int CacheLimit = 4096;

    private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(0.5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private CFSharedZLevelsSystem _levels = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<OccluderComponent> _occluders = default!;

    // A cache, not game state: it is rebuilt from the world whenever it is asked.
    private readonly Dictionary<(MapId, Vector2i), (CFLightLevel Level, TimeSpan At)> _cache = new();
    // PointLightComponent has a different concrete type on each side. Snapshot only lights, once per
    // tick with an uncached query. Looking up every entity on eleven decks for each tile is expensive.
    private Type? _lightType;
    private TimeSpan? _sampleTime;
    private readonly Dictionary<MapId, List<(Vector2 Source, float Radius, float Energy, EntityUid Emitter)>> _samples = new();

    /// <summary>Whether light counts at all. Off, everywhere is bright.</summary>
    public bool Enabled => _cfg.GetCVar(CFCVars.LightRules);

    /// <summary>How bright it is where this creature stands.</summary>
    public CFLightLevel LevelAt(EntityUid uid)
    {
        return LevelAt(_transform.GetMapCoordinates(uid));
    }

    public CFLightLevel LevelAt(MapCoordinates coords)
    {
        if (!Enabled || coords.MapId == MapId.Nullspace)
            return CFLightLevel.Bright;

        var key = (coords.MapId, new Vector2i((int) MathF.Floor(coords.X), (int) MathF.Floor(coords.Y)));
        var now = _timing.CurTime;
        if (_cache.TryGetValue(key, out var kept) && now >= kept.At && now - kept.At < CacheTime)
            return kept.Level;

        var level = Compute(coords);
        if (_cache.Count >= CacheLimit)
            _cache.Clear();

        _cache[key] = (level, now);
        return level;
    }

    /// <summary>Forgets what was worked out. For tests, and for anything that changes the light and asks at once.</summary>
    public void Forget()
    {
        _sampleTime = null;
        _cache.Clear();
    }

    /// <summary>How bright a location looks to one creature. Shroud of Night leaves the room's light alone.</summary>
    public CFLightLevel PerceivedLight(EntityUid target, EntityUid observer)
    {
        var level = LevelAt(target);
        return level == CFLightLevel.Bright && Shrouded(observer) ? CFLightLevel.Dim : level;
    }

    private bool Shrouded(EntityUid observer)
    {
        return CompOrNull<CFConditionComponent>(observer)?.Values.GetValueOrDefault(CFConditionKind.Shrouded) > 0;
    }

    /// <summary>What the light where <paramref name="target"/> stands does to <paramref name="observer"/>'s view of it.</summary>
    public CFObscured Obscured(EntityUid target, EntityUid observer)
    {
        // Only eyes are fooled by the dark: a trap or an object rolls no flat check.
        if (target == observer || !HasComp<MobStateComponent>(observer) || PreciseSense(observer, target))
            return CFObscured.None;
        if (CompOrNull<CFSensesComponent>(observer)?.Sightless == true)
            return CFObscured.Hidden;
        if (TryComp(observer, out CFSporeVisionComponent? spores)
            && (_transform.GetWorldPosition(observer) - _transform.GetWorldPosition(target)).Length() * CFMelee.FeetPerTile > spores.Feet)
            return CFObscured.Hidden;
        var shroud = Shrouded(observer);
        var seesInDark = SeesInDarkness(observer);
        if (shroud && CompOrNull<CFSensesComponent>(observer)?.GreaterDarkvision != true && HasComp<MobStateComponent>(target))
            return !seesInDark && LevelAt(target) == CFLightLevel.Darkness ? CFObscured.Hidden : CFObscured.Concealed;

        if (Enabled && seesInDark && CompOrNull<CFSensesComponent>(observer)?.GreaterDarkvision != true
            && IsDarkened(Transform(target).Coordinates, deep: true))
            return CFObscured.Concealed;

        if (!Enabled || seesInDark)
            return CFObscured.None;

        // Nobody looks out of magical darkness either.
        if (IsDarkened(Transform(observer).Coordinates))
            return CFObscured.Hidden;

        switch (PerceivedLight(target, observer))
        {
            case CFLightLevel.Bright:
                return CFObscured.None;
            case CFLightLevel.Dim:
                return SeesInDimLight(observer) ? CFObscured.None : CFObscured.Concealed;
            default:
                return CFObscured.Hidden;
        }
    }

    /// <summary>A precise nonvisual sense can locate a nearby creature despite darkness or a visual effect.</summary>
    public bool PreciseSense(EntityUid observer, EntityUid target)
    {
        if (!TryComp(observer, out CFSensesComponent? senses) || !HasComp<MobStateComponent>(target))
            return false;

        var feet = Math.Max(senses.PreciseScentFeet, senses.MotionSenseFeet);
        if (senses.FoeScentFeet > feet && EntityManager.System<Content.Shared.CF.Factions.CFFactionSystem>().CanHarm(observer, target))
            feet = senses.FoeScentFeet;
        if (senses.EcholocationFeet > feet && !EntityManager.System<CFConditionSystem>().Deafened(observer))
            feet = senses.EcholocationFeet;

        // InRange uses strict inequality. A creature exactly at the listed range is still sensed.
        return feet > 0 && _transform.InRange((observer, null), (target, null), MathF.BitIncrement(feet / CFMelee.FeetPerTile));
    }

    public bool SeesInDimLight(EntityUid uid)
    {
        return CompOrNull<CFSensesComponent>(uid)?.LowLightVision == true
            || CompOrNull<Content.Shared.CF.Spells.CFHumanoidFormComponent>(uid)?.LowLight == true
            || HasComp<Content.Shared.CF.Items.CFLentLowLightComponent>(uid);
    }

    /// <summary>Darkvision, from birth, an elixir or spell, or a Rage.</summary>
    public bool SeesInDarkness(EntityUid uid)
    {
        if (CompOrNull<CFSensesComponent>(uid)?.Darkvision == true
            || CompOrNull<Content.Shared.CF.Spells.CFHumanoidFormComponent>(uid)?.Darkvision == true)
            return true;

        if (CompOrNull<CFConditionComponent>(uid)?.TimedDarkvision == true)
            return true;

        return CompOrNull<CFCombatOptionsComponent>(uid) is { Raging: true, RageDarkvision: true };
    }

    private static readonly Color[] GlowColors =
    [
        Color.FromHex("#FFE9B0"),
        Color.FromHex("#9FE8E0"),
        Color.FromHex("#D0A8FF"),
        Color.FromHex("#FF99AA"),
    ];

    /// <summary>Use the light on the character itself, leaving held lanterns and spell orbs alone.</summary>
    public bool ChangeGlow(EntityUid mob, bool changeColor)
    {
        if (!_lights.TryGetLight(mob, out var light))
            return false;

        if (changeColor)
        {
            var next = (Array.IndexOf(GlowColors, light.Color) + 1) % GlowColors.Length;
            _lights.SetColor(mob, GlowColors[next], light);
        }
        else
            _lights.SetEnabled(mob, !light.Enabled, light);

        Forget();
        return true;
    }

    private const float StoreyTiles = CFFallRules.LevelFeet / CFMelee.FeetPerTile;

    private bool IsDarkened(EntityCoordinates at, bool deep = false)
    {
        return EntityManager.System<Content.Shared.CF.Surfaces.CFSurfaceReactionSystem>().IsDarkened(at, deep);
    }

    public bool InMagicalLight(EntityUid uid)
    {
        var coords = _transform.GetMapCoordinates(uid);
        return coords.MapId != MapId.Nullspace && Compute(coords, magicalOnly: true) != CFLightLevel.Darkness;
    }

    private CFLightLevel Compute(MapCoordinates coords, bool magicalOnly = false)
    {
        // The coordinates have to be the grid's: the darkness lies on its tiles.
        if (_maps.TryFindGridAt(coords, out var grid, out _) && IsDarkened(_transform.ToCoordinates(grid, coords)))
            return CFLightLevel.Darkness;

        var level = magicalOnly ? CFLightLevel.Darkness : Ambient(coords);
        if (level == CFLightLevel.Bright)
            return level;

        SampleLights();

        // Walk from the observer's floor to the source, without looking through a gap in the network.
        _path[0] = coords.MapId;
        level = PointLights(coords.Position, 0, 0, level, magicalOnly);
        if (level == CFLightLevel.Bright || !_maps.TryGetMap(coords.MapId, out var map)
            || !TryComp(map, out CFZMapComponent? layer))
            return level;

        for (var direction = -1; direction <= 1; direction += 2)
        {
            for (var i = 1; i <= MaxStoreys; i++)
            {
                if (!_levels.TryMapOffset((map.Value, layer), i * direction, out _, out var other))
                    break;

                _path[i] = other.MapId;
                level = PointLights(coords.Position, i, direction, level, magicalOnly);
                if (level == CFLightLevel.Bright)
                    return level;
            }
        }

        return level;
    }

    private void SampleLights()
    {
        if (_sampleTime == _timing.CurTime)
            return;

        _sampleTime = _timing.CurTime;
        foreach (var (map, lights) in _samples)
        {
            if (lights.Count == 0)
                _samples.Remove(map);
            else
                lights.Clear();
        }

        _lightType ??= _factory.GetRegistration("PointLight").Type;
        var query = EntityManager.AllEntityQueryEnumerator(_lightType);
        while (query.MoveNext(out var uid, out var component))
        {
            if (component is not SharedPointLightComponent light || !light.Enabled
                || light.ContainerOccluded || light.Energy <= 0f || light.Radius <= 0f)
                continue;

            var source = _transform.GetMapCoordinates(uid);
            if (source.MapId == MapId.Nullspace)
                continue;

            if (!_samples.TryGetValue(source.MapId, out var list))
                _samples[source.MapId] = list = new();

            list.Add((source.Position, light.Radius, light.Energy, uid));
        }
    }

    private CFLightLevel PointLights(Vector2 target, int floors, int direction, CFLightLevel level, bool magicalOnly)
    {
        var rise = floors * StoreyTiles;
        if (!_samples.TryGetValue(_path[floors], out var samples))
            return level;

        foreach (var (source, radius, energy, emitter) in samples)
        {
            var distance = MathF.Sqrt(Vector2.DistanceSquared(target, source) + rise * rise);
            if (distance > radius)
                continue;

            if (magicalOnly && !HasComp<Magic.CFLightOrbComponent>(emitter)
                && !EntityManager.System<Magic.CFMagicSenseSystem>().IsMagical(emitter))
                continue;

            var reached = energy >= BrightEnergy && distance <= radius * BrightShare
                ? CFLightLevel.Bright : CFLightLevel.Dim;
            if (reached <= level || !LightPath(target, source, floors, direction))
                continue;

            level = reached;
            if (level == CFLightLevel.Bright)
                break;
        }

        return level;
    }

    /// <summary>Both eyes and lamps are halfway up their storey. Check each segment on its own map.</summary>
    private bool LightPath(Vector2 target, Vector2 source, int floors, int direction)
    {
        var previous = target;
        for (var i = 1; i <= floors; i++)
        {
            var crossing = Vector2.Lerp(target, source, (i - 0.5f) / floors);
            if (Blocked(_path[i - 1], previous, crossing, Vector2.Distance(previous, crossing)))
                return false;

            var above = new MapCoordinates(crossing, direction > 0 ? _path[i] : _path[i - 1]);
            if (_maps.TryFindGridAt(above, out var gridUid, out var grid)
                && !CFZLevelOpenings.IsOpeningTile((gridUid, grid), _maps.TileIndicesFor(gridUid, grid, above), _maps, _tiles))
                return false;

            var below = new MapCoordinates(crossing, direction > 0 ? _path[i - 1] : _path[i]);
            if (RoofAt(below))
                return false;

            previous = crossing;
        }

        return !Blocked(_path[floors], previous, source, Vector2.Distance(previous, source));
    }

    private bool RoofAt(MapCoordinates coords)
    {
        return _maps.TryFindGridAt(coords, out var gridUid, out var grid)
            && TryComp(gridUid, out RoofComponent? roof)
            && _roof.IsRooved((gridUid, grid, roof), _maps.TileIndicesFor(gridUid, grid, coords));
    }

    /// <summary>The sky's light: none under a roof, otherwise the sun by time of day or the map's fixed ambient light.</summary>
    private CFLightLevel Ambient(MapCoordinates coords)
    {
        if (!_maps.TryGetMap(coords.MapId, out var mapUid) || !TryComp(mapUid, out MapLightComponent? ambient))
            return CFLightLevel.Darkness;

        if (RoofAt(coords))
            return CFLightLevel.Darkness;

        if (TryComp(mapUid, out LightCycleComponent? cycle) && cycle.Enabled)
        {
            // The same clock the client draws the sky by.
            var time = (float) _timing.CurTime
                .Add(cycle.Offset)
                .Subtract(_ticker.RoundStartTimeSpan)
                .Subtract(_metadata.GetPauseTime(mapUid.Value))
                .TotalSeconds;

            // Night outdoors is moonlight: dim, never darkness.
            return IsDaylight(cycle, time) ? CFLightLevel.Bright : CFLightLevel.Dim;
        }

        var color = ambient.AmbientLightColor;
        var brightness = 0.2126f * color.R + 0.7152f * color.G + 0.0722f * color.B;
        return brightness >= BrightAmbient ? CFLightLevel.Bright : brightness >= DimAmbient ? CFLightLevel.Dim : CFLightLevel.Darkness;
    }

    /// <summary>Something that stops light stands between the two points. Creatures do not.</summary>
    private bool Blocked(MapId map, Vector2 from, Vector2 to, float distance)
    {
        if (distance < 0.01f)
            return false;

        var ray = new CollisionRay(from, (to - from) / distance, (int) CollisionGroup.Opaque);
        foreach (var _ in _physics.IntersectRayWithPredicate(map, ray, distance, uid => !_occluders.TryComp(uid, out var occluder) || !occluder.Enabled))
            return true;

        return false;
    }
}
