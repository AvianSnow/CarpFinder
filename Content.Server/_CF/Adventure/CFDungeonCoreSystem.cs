using Content.Server.CF.Airship;
using Content.Server.CF.Character;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Destructible;
using Content.Shared.Popups;

namespace Content.Server.CF.Adventure;

/// <summary>
/// The dungeon core at the end of an adventure. When it breaks, every character on its floors, and aboard the airship
/// that brought them, gains its XP, and that airship starts its countdown home.
/// </summary>
public sealed partial class CFDungeonCoreSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFSharedZLevelsSystem _zLevels = default!;
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFAirshipNavigatorSystem _navigator = default!;

    [SubscribeLocalEvent]
    private void OnDestroyed(Entity<CFDungeonCoreComponent> ent, ref DestructionEventArgs args)
    {
        if (Transform(ent).MapUid is not { } map)
            return;

        var floors = Floors(map);
        EntityUid? airship = null;
        Entity<CFAirshipNavigatorComponent>? navigator = null;
        if (_navigator.TryGetNavigatorAt(map, out var found))
        {
            navigator = found;
            if (_navigator.TryGetAirship(found, out var ship))
                airship = ship;
        }

        var group = Group(floors, airship);
        _experience.AwardGroup(group, ent.Comp.Xp);
        foreach (var member in group)
        {
            EntityManager.System<CFHeroPointSystem>().Award(member);
            _popup.PopupEntity(Loc.GetString("cf-dungeon-core-broken"), member, member, PopupType.Large);
        }

        if (navigator is { } voyage)
            _navigator.BeginReturn(voyage, group);
    }

    /// <summary>The map and, if it has levels, every other map of its z-network.</summary>
    private HashSet<EntityUid> Floors(EntityUid map)
    {
        var floors = new HashSet<EntityUid> { map };
        if (_zLevels.TryGetMapNetwork(map, out var network))
            floors.UnionWith(network.Comp.ZLevelByEntity.Keys);

        return floors;
    }

    /// <summary>Every character on the floors or aboard the airship: everyone who came on the adventure.</summary>
    private List<EntityUid> Group(HashSet<EntityUid> floors, EntityUid? airship)
    {
        var group = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFExperienceComponent, CFCombatantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapUid is { } on && floors.Contains(on) || airship != null && xform.GridUid == airship)
                group.Add(uid);
        }

        return group;
    }
}
