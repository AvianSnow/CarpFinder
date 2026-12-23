using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Spells;

[RegisterComponent]
public sealed partial class CFTelekineticHandComponent : Component;

[RegisterComponent]
public sealed partial class CFMoveObjectComponent : Component;

[RegisterComponent]
public sealed partial class CFHandGripComponent : Component
{
    public EntityUid Item;
    public EntityUid? Action;
}

public sealed partial class CFMoveObjectEvent : WorldTargetActionEvent;

public sealed partial class CFTelekineticHandEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } item)
            entities.System<CFTelekineticHandSystem>().Hold(args.User, item);
    }
}

/// <summary>One Move Object per round while the caster sustains the hand. It never takes possession of an item.</summary>
public sealed partial class CFTelekineticHandSystem : EntitySystem
{
    private static readonly EntProtoId MoveAction = "CFActMoveObject";
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private CFEncumbranceSystem _bulk = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFSpellSystem _spells = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private int Rank(EntityUid caster) => CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(caster)?.Level ?? 1);

    private bool InReach(EntityUid caster, MapCoordinates point)
    {
        var from = _transform.GetMapCoordinates(caster);
        var range = Rank(caster) >= 5 ? 12f : 6f;
        return from.MapId == point.MapId && (from.Position - point.Position).LengthSquared() <= range * range
               && _interaction.InRangeUnobstructed(caster, point, range);
    }

    private bool Loose(EntityUid item)
    {
        return !TerminatingOrDeleted(item) && HasComp<ItemComponent>(item) && !HasComp<MobStateComponent>(item)
               && !Transform(item).Anchored && !_containers.IsEntityInContainer(item);
    }

    public bool CanLift(EntityUid caster, EntityUid item)
    {
        var limit = Rank(caster) switch
        {
            >= 7 => 2 * CFBulk.One,
            >= 3 => CFBulk.One,
            _ => CFBulk.Light,
        };
        return Loose(item) && InReach(caster, _transform.GetMapCoordinates(item))
               && _bulk.ItemAndContentsTenths(item) <= limit && _blocker.CanPickup(caster, item);
    }

    public void Hold(EntityUid caster, EntityUid item)
    {
        if (!_net.IsServer || !CanLift(caster, item))
            return;

        var grip = EnsureComp<CFHandGripComponent>(caster);
        grip.Item = item;
        _actions.AddAction(caster, ref grip.Action, MoveAction);
        _popup.PopupEntity(Loc.GetString("cf-hand-grip"), caster, caster);
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFMoveObjectComponent> action, ref CFMoveObjectEvent args)
    {
        var caster = args.Performer;
        if (args.Handled || !_net.IsServer || !TryComp(caster, out CFHandGripComponent? grip)
            || grip.Action != action.Owner || !_spells.IsSustaining(caster, "TelekineticHand"))
            return;

        var destination = _transform.ToMapCoordinates(args.Target);
        if (!CanLift(caster, grip.Item) || !InReach(caster, destination)
            || (_transform.GetMapCoordinates(grip.Item).Position - destination.Position).LengthSquared() > 16f
            || !_interaction.InRangeUnobstructed(grip.Item, destination, 4f)
            || !_maps.TryFindGridAt(destination, out var grid, out var map)
            || Transform(grip.Item).GridUid != grid
            || _turf.IsTileBlocked(grid, _maps.TileIndicesFor(grid, map, destination), CollisionGroup.Impassable))
        {
            _popup.PopupEntity(Loc.GetString("cf-hand-blocked"), caster, caster);
            return;
        }

        _transform.SetMapCoordinates(grip.Item, destination);
        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFHandGripComponent>();
        while (query.MoveNext(out var caster, out var grip))
        {
            var cast = CompOrNull<CFSustainedCastsComponent>(caster)?.Casts.Find(c => c.Spell.Id == "TelekineticHand");
            if (cast != null && Loose(grip.Item) && _spells.IsSustaining(caster, cast.Spell))
                continue;

            if (cast != null)
                _spells.EndSustained(caster, cast);
            _actions.RemoveAction(grip.Action);
            RemCompDeferred<CFHandGripComponent>(caster);
        }
    }
}
