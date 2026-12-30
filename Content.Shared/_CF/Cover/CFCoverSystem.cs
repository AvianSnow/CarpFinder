using Content.Shared.CF.Actions;
using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Terrain;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Profiling;

namespace Content.Shared.CF.Cover;

/// <summary>How much stands between an attacker and a creature.</summary>
public enum CFCover : byte
{
    None,

    /// <summary>Another creature is in the way: +1 to AC and nothing else.</summary>
    Lesser,

    /// <summary>A corner or the like: +2 to AC, to Reflex against areas and to Stealth.</summary>
    Standard,

    /// <summary>All but a sliver is behind something: +4 to the same.</summary>
    Greater,
}

/// <summary>A creature that used Take Cover, and where. Leaving the spot or attacking ends it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFTookCoverComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityCoordinates Position;
}

/// <summary>
/// Cover, for Strikes, spell attacks, Reflex saves against areas, and Stealth. Three sight lines are drawn to the
/// creature's centre and sides, so a corner gives cover and a whole wall gives greater cover. The rules count grid
/// corners instead.
/// </summary>
public sealed partial class CFCoverSystem : EntitySystem
{
    /// <summary>How far a creature may shift and still be where it took cover.</summary>
    private const float TakeCoverSlack = 0.5f;

    /// <summary>How far away an enemy can be and still count for whether there is cover to take: 60 feet.</summary>
    private const float AwarenessTiles = 12f;

    [Dependency] private INetManager _net = default!;
    [Dependency] private ProfManager _prof = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFSightLineSystem _lines = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    private readonly CFBufferPool<EntityUid> _uids = new();
    private readonly CFBufferPool<Entity<MobStateComponent>> _mobs = new();

    /// <summary>The cover <paramref name="target"/> has from <paramref name="attacker"/>.</summary>
    /// <param name="ranged">A prone creature that took cover only has it against ranged attacks.</param>
    /// <param name="creatures">Whether a creature in the way counts, as lesser cover.</param>
    public CFCover Cover(EntityUid target, EntityUid attacker, bool ranged = true, bool creatures = true)
    {
        return Cover(target, _transform.GetMapCoordinates(attacker), attacker, ranged, creatures);
    }

    /// <summary>The cover <paramref name="target"/> has from a point, such as where an area starts.</summary>
    public CFCover Cover(EntityUid target, MapCoordinates from, EntityUid? attacker = null, bool ranged = true, bool creatures = true)
    {
        using var zone = _prof.Group("CF.Cover");
        var to = _transform.GetMapCoordinates(target);
        if (from.MapId != to.MapId)
            return CFCover.Greater;

        // One walk finds the walls and the creatures between, whether or not the second is needed.
        using var between = _uids.Rent();
        var cover = _lines.Cover(from, to, target, attacker, creatures ? between.List : null);
        if (cover < CFCover.Standard && attacker is { } source && _water.StudentCover(target, source))
            cover = CFCover.Standard;
        if (TookCover(target))
        {
            if (cover == CFCover.Standard)
                cover = CFCover.Greater;
            else if (cover == CFCover.None && ranged && _conditions.IsProne(target))
                cover = CFCover.Greater;
            else if (cover == CFCover.None && ForestCover(target))
                cover = CFCover.Standard;
        }

        if (cover != CFCover.None || !creatures)
            return cover;

        if (ranged && EntityManager.System<CFTerrainSystem>().RiverMist(target)
            || EntityManager.System<CFCompanionSupportSystem>().Helps(target, CFSupportAid.Cover))
            return CFCover.Lesser;

        return CreatureCovers(between.List, target, attacker) ? CFCover.Lesser : CFCover.None;
    }

    /// <summary>
    /// The circumstance bonus to AC cover gives against this attacker, beyond what a raised shield or another
    /// circumstance bonus already gives: they do not add up.
    /// </summary>
    public int AcBonus(EntityUid target, EntityUid attacker, bool ranged, bool ignoreLesser = false)
    {
        if (target == attacker)
            return 0;

        var perfectAim = HasComp<CFHobgoblinArcherComponent>(attacker);
        var cover = Cover(target, attacker, ranged, creatures: !ignoreLesser && !perfectAim);
        if (perfectAim && cover is CFCover.Lesser or CFCover.Standard)
            return 0;

        var existing = Math.Max(_shields.RaisedBonus(target), _bonuses.TotalOfType(target, CFBonusStat.ArmorClass, CFBonusType.Circumstance));
        if (cover != CFCover.None && existing == 0 && HasComp<CFHobgoblinFormationComponent>(target))
            existing = EntityManager.System<CFWarbandSystem>().Formation(target);
        return Beyond(Bonus(cover), existing);
    }

    /// <summary>The circumstance bonus to a Reflex save against an area that starts at <paramref name="origin"/>.</summary>
    public int ReflexBonus(EntityUid target, MapCoordinates origin)
    {
        var cover = Cover(target, origin, creatures: false);
        var other = _bonuses.TotalOfType(target, CFBonusStat.Reflex, CFBonusType.Circumstance);
        // DefenseStatus already includes the ordinary +1 for Formation.
        if (HasComp<CFHobgoblinFormationComponent>(target)
            && EntityManager.System<CFWarbandSystem>().Formation(target, areaReflex: true) == 2)
            return Beyond(Math.Max(2, Bonus(cover)), Math.Max(1, other));

        return Beyond(Bonus(cover), other);
    }

    /// <summary>The circumstance bonus to Stealth against this observer. Above zero is what Hide and Sneak need.</summary>
    public int StealthBonus(EntityUid creature, EntityUid observer)
    {
        return Bonus(Cover(creature, observer, ranged: false, creatures: false));
    }

    public static int Bonus(CFCover cover)
    {
        return cover switch
        {
            CFCover.Lesser => 1,
            CFCover.Standard => 2,
            CFCover.Greater => 4,
            _ => 0,
        };
    }

    private static int Beyond(int bonus, int already)
    {
        return Math.Max(0, bonus - Math.Max(0, already));
    }

    #region Take Cover

    /// <summary>Whether the creature took cover and is still where it did.</summary>
    public bool TookCover(EntityUid uid)
    {
        return TryComp(uid, out CFTookCoverComponent? took)
               && took.Position.TryDistance(EntityManager, Transform(uid).Coordinates, out var distance)
               && distance < TakeCoverSlack;
    }

    private bool ForestCover(EntityUid uid)
    {
        return CompOrNull<CFCombatOptionsComponent>(uid)?.ForestCover == true
            && EntityManager.System<CFTerrainSystem>().OnNaturalTerrain(uid, CFTerrainCause.Plants);
    }

    /// <summary>Prone, in suitable foliage, or behind cover from a nearby enemy.</summary>
    public bool CanTakeCover(EntityUid user)
    {
        using var zone = _prof.Group("CF.CanTakeCover");
        if (TookCover(user))
            return false;

        if (_conditions.IsProne(user) || ForestCover(user))
            return true;

        using var near = _mobs.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(user), AwarenessTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var mob in near.List)
        {
            if (mob.Owner != user
                && _mobState.IsAlive(mob)
                && _factions.CanHarm(mob, user)
                && Cover(user, mob.Owner, creatures: false) >= CFCover.Standard)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// One action. Cover from walls counts as greater cover, and a prone creature has greater cover against ranged
    /// attacks, until it leaves the spot or makes an attack roll. The rules end it on any move.
    /// </summary>
    public bool TryTakeCover(EntityUid user)
    {
        if (!_net.IsServer)
            return false;

        if (!CanTakeCover(user))
        {
            _popup.PopupEntity(Loc.GetString("cf-cover-nothing"), user, user);
            return false;
        }

        if (!_actions.TrySpendActions(user, 1))
            return false;

        var took = EnsureComp<CFTookCoverComponent>(user);
        took.Position = Transform(user).Coordinates;
        Dirty(user, took);
        _popup.PopupEntity(Loc.GetString("cf-cover-taken"), user, user);
        return true;
    }

    /// <summary>Any attack roll ends Take Cover.</summary>
    public void EndCover(EntityUid user)
    {
        if (_net.IsServer && HasComp<CFTookCoverComponent>(user))
            RemComp<CFTookCoverComponent>(user);
    }

    #endregion

    #region Sight lines

    /// <summary>
    /// The cover walls give a creature at <paramref name="to"/> from <paramref name="from"/>, as if it stood there: for
    /// judging a tile it might walk to. <paramref name="self"/> and <paramref name="other"/> are left out of the lines.
    /// </summary>
    public CFCover WallsBetween(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null)
    {
        return _lines.Cover(from, to, self, other);
    }

    /// <summary>Whether the line between the two centres is clear of walls, so a shot from one reaches the other.</summary>
    public bool ClearLine(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null)
    {
        return _lines.ClearLine(from, to, self, other);
    }

    /// <summary>One open ray suffices. Aiming overlays check every tile, so stop at the first clear ray.</summary>
    public bool HasLineOfEffect(MapCoordinates from, MapCoordinates to, EntityUid self, EntityUid? other = null)
    {
        return _lines.HasLineOfEffect(from, to, self, other);
    }

    /// <summary>One of the creatures on the line between them is alive, and does not make way for the attacker.</summary>
    private bool CreatureCovers(List<EntityUid> between, EntityUid target, EntityUid? attacker)
    {
        foreach (var blocker in between)
        {
            if (!_mobState.IsAlive(blocker))
                continue;

            if (attacker is { } shooter
                && (CompOrNull<CFCombatOptionsComponent>(blocker)?.PhalanxFormation == true || HasComp<CFAimAidingComponent>(blocker))
                && _factions.GetAlliance(shooter, blocker) == CFAlliance.Party
                && _factions.GetAlliance(shooter, target) == CFAlliance.Opposition)
                continue;

            return true;
        }

        return false;
    }

    #endregion
}
