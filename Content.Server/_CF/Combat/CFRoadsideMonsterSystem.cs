using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Terrain;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFBanditAmbushComponent : Component;

[RegisterComponent]
public sealed partial class CFScamperComponent : Component;

[RegisterComponent]
public sealed partial class CFTrapDefenseComponent : Component;

public sealed partial class CFRoadsideMonsterSystem : EntitySystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    // Hide and Create a Diversion both leave the attacker unseen. The first attack starts initiative in CF.
    [SubscribeLocalEvent]
    private void OnAmbush(Entity<CFBanditAmbushComponent> ent, ref CFFightStartedEvent args)
    {
        if (args.Attacking && !_conditions.CannotActHostile(ent) && !_conditions.IsCharmedAgainst(ent, args.Opponent)
            && _stealth.IsUnseenBy(ent, args.Opponent)
            && _factions.CanHarm(ent, args.Opponent)
            && _interaction.InRangeUnobstructed(ent.Owner, args.Opponent, 6f))
            _conditions.TryDemoralize(ent, args.Opponent);
    }

    [SubscribeLocalEvent]
    private void OnScoutInit(Entity<CFTrapDefenseComponent> ent, ref MapInitEvent args)
    {
        _bonuses.AddPermanentBonus(ent, CFBonusStat.Saves, CFBonusType.Circumstance, 1, trait: "Trap");
        _bonuses.AddPermanentBonus(ent, CFBonusStat.ArmorClass, CFBonusType.Circumstance, 1, trait: "Trap");
    }

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFScamperComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterScamper"));
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFScamperComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (args.Button == CFMonsterButton.Scamper)
            args.Done = TryScamper(ent);
    }

    private EntityUid? AdjacentFoe(EntityUid scout, MapCoordinates point)
    {
        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(point, CFMelee.MeleeRange))
        {
            if (_mobs.IsAlive(other) && _factions.GetAlliance(scout, other) == CFAlliance.Opposition
                && !_stealth.IsUnseenBy(other, scout)
                && Vector2.DistanceSquared(point.Position, _transform.GetWorldPosition(other)) <= CFMelee.MeleeRange * CFMelee.MeleeRange)
                return other;
        }

        return null;
    }

    /// <summary>Take the longest clear straight retreat from a visible adjacent enemy.</summary>
    public bool TryScamper(EntityUid scout)
    {
        if (!HasComp<CFScamperComponent>(scout) || !_mobs.IsAlive(scout) || !_blocker.CanMove(scout)
            || _conditions.IsProne(scout) || _conditions.Incapacitated(scout)
            || _conditions.Has(scout, CFConditionKind.Immobilized) || _conditions.Has(scout, CFConditionKind.Restrained)
            || Transform(scout).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map)
            || !TryComp(scout, out CFCombatantComponent? combat))
            return false;

        var here = _transform.GetMapCoordinates(scout);
        if (AdjacentFoe(scout, here) is not { } enemy || !_interaction.InRangeUnobstructed(scout, enemy, CFMelee.MeleeRange))
            return false;

        var away = here.Position - _transform.GetWorldPosition(enemy);
        if (away.LengthSquared() < 0.01f)
            return false;

        away = Vector2.Normalize(away);
        var remaining = combat.SpeedFeet + 5;
        var end = here;
        for (var i = 1; remaining >= 5; i++)
        {
            var next = new MapCoordinates(here.Position + away * i, here.MapId);
            var tile = _maps.WorldToTile(grid, map, next.Position);
            if (!_maps.TryGetTileRef(grid, map, tile, out var floor) || floor.Tile.IsEmpty
                || !_interaction.InRangeUnobstructed(scout, next, i + 0.1f))
                break;

            remaining -= 5 * (1 + _terrain.PathLevel(scout, grid, map, tile, individual: true));
            if (remaining >= 0 && AdjacentFoe(scout, next) == null)
                end = next;
        }

        if (end.Position == here.Position || !_actions.TrySpendActions(scout, 1))
            return false;

        _stealth.Reveal(scout);
        foreach (var (watcher, sensor) in _lookup.GetEntitiesInRange<CFFlankSensorComponent>(here, 6f))
        {
            if (watcher == scout || !_sizes.InReach(watcher, scout, sensor.ReachFeet)
                || Vector2.Distance(_transform.GetWorldPosition(watcher), end.Position) <= _sizes.ReachTo(watcher, scout, sensor.ReachFeet))
                continue;

            _reactions.AnswerScamper(watcher, scout);
            if (!_mobs.IsAlive(scout) || !_blocker.CanMove(scout) || _conditions.IsProne(scout)
                || _conditions.Has(scout, CFConditionKind.Immobilized) || _conditions.Has(scout, CFConditionKind.Restrained))
                return true;
        }

        _transform.SetMapCoordinates(scout, end);
        return true;
    }
}
