using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Items;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Server.CF.Items;

/// <summary>Magic items that are mostly fun: miniatures, the Immovable Rod, a loaded coin, and two curses.</summary>
public sealed partial class CFMagicToySystem : EntitySystem
{
    private const string RodFixture = "cf-immovable";
    private const int RodLayer = (int) (CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable | CollisionGroup.LowImpassable);

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var bags = EntityQueryEnumerator<CFWeaselBagComponent>();
        while (bags.MoveNext(out var uid, out var bag))
        {
            if (bag.Taken.Count > 0)
                Rummage((uid, bag));
        }

        var careless = EntityQueryEnumerator<CFCarelessComponent>();
        while (careless.MoveNext(out var uid, out var comp))
        {
            if (comp.Taken.Count > 0)
                Fumble((uid, comp));
        }
    }

    #region Set down in front

    /// <summary>The middle of the open floor tile in front of a creature, or null when something is in the way.</summary>
    private EntityCoordinates? InFront(EntityUid user)
    {
        var ahead = Transform(user).Coordinates.Offset(Transform(user).LocalRotation.ToWorldVec());
        if (_turf.TryGetTileRef(ahead, out var tile) && !tile.Value.Tile.IsEmpty
            && !_turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask))
        {
            return _turf.GetTileCenter(tile.Value);
        }

        _popup.PopupEntity(Loc.GetString("cf-toy-no-room"), user, user);
        return null;
    }

    [SubscribeLocalEvent]
    private void OnUnfold(Entity<CFUnfoldsComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (InFront(args.User) is not { } where || !_actions.TrySpendActions(args.User, 1))
            return;

        SpawnAttachedTo(ent.Comp.Into, where);
        _audio.PlayPvs(ent.Comp.Sound, where);
        QueueDel(ent);
    }

    [SubscribeLocalEvent]
    private void OnRodUsed(Entity<CFImmovableRodComponent> rod, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (InFront(args.User) is not { } where || !_actions.TrySpendActions(args.User, 1)
            || !_hands.TryDrop(args.User, rod, where, checkActionBlocker: false))
        {
            return;
        }

        _transform.SetCoordinates(rod, where);
        _transform.SetLocalRotation(rod, Angle.Zero);
        SetLocked(rod, true);
        _popup.PopupEntity(Loc.GetString("cf-toy-rod-locked"), rod);
    }

    /// <summary>Stock never picks up a thing that is fixed in place, so the button is pressed first.</summary>
    [SubscribeLocalEvent]
    private void OnRodPressed(Entity<CFImmovableRodComponent> rod, ref InteractHandEvent args)
    {
        if (args.Handled || !rod.Comp.Locked)
            return;

        args.Handled = true;
        SetLocked(rod, false);
        if (_hands.TryPickupAnyHand(args.User, rod))
            _popup.PopupEntity(Loc.GetString("cf-toy-rod-unlocked"), args.User, args.User);
        else
            SetLocked(rod, true);
    }

    private void SetLocked(Entity<CFImmovableRodComponent> rod, bool locked)
    {
        rod.Comp.Locked = locked;
        if (TryComp(rod, out CFZPhysicsComponent? falling))
            falling.VelocityGravity = !locked;

        if (!locked)
        {
            _fixtures.DestroyFixture(rod, RodFixture);
            _physics.SetBodyType(rod, BodyType.Dynamic);
            return;
        }

        var shape = new PolygonShape();
        shape.SetAsBox(0.45f, 0.45f);
        _fixtures.TryCreateFixture(rod, shape, RodFixture, hard: true, collisionLayer: RodLayer);
        _physics.SetBodyType(rod, BodyType.Static);
        _physics.SetCanCollide(rod, true);
    }

    #endregion

    #region The coin

    [SubscribeLocalEvent]
    private void OnToss(Entity<CFTrickCoinComponent> coin, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var heads = Lands(coin.Comp);
        _audio.PlayPvs(coin.Comp.Sound, args.User);
        _popup.PopupEntity(Loc.GetString(heads ? "cf-toy-coin-heads" : "cf-toy-coin-tails"), args.User);
    }

    /// <summary>Whether it comes up heads.</summary>
    public bool Lands(CFTrickCoinComponent coin)
    {
        return coin.Side switch
        {
            CFCoinSide.Heads => true,
            CFCoinSide.Tails => false,
            _ => _random.Prob(0.5f),
        };
    }

    [SubscribeLocalEvent]
    private void OnCoinVerbs(Entity<CFTrickCoinComponent> coin, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_hands.IsHolding(args.User, coin))
            return;

        var user = args.User;
        foreach (var side in new[] { CFCoinSide.Heads, CFCoinSide.Tails, CFCoinSide.Fair })
        {
            if (side == coin.Comp.Side)
                continue;

            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString($"cf-toy-coin-rub-{side.ToString().ToLowerInvariant()}"),
                Act = () => coin.Comp.Side = side,
            });
        }
    }

    #endregion

    [SubscribeLocalEvent]
    private void OnEmptied(Entity<CFSpentWhenEmptyComponent> bag, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == Content.Shared.Storage.StorageComponent.ContainerId
            && args.Container.ContainedEntities.Count == 0
            && !TerminatingOrDeleted(bag))
        {
            QueueDel(bag);
        }
    }

    [SubscribeLocalEvent]
    private void OnFadingLetGo(Entity<CFFadesUnheldComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            EnsureComp<TimedDespawnComponent>(ent).Lifetime = ent.Comp.Seconds;
    }

    [SubscribeLocalEvent]
    private void OnFadingTaken(Entity<CFFadesUnheldComponent> ent, ref GotEquippedHandEvent args)
    {
        RemComp<TimedDespawnComponent>(ent);
    }

    #region Curses

    [SubscribeLocalEvent]
    private void OnTakenOut(Entity<CFWeaselBagComponent> bag, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == Content.Shared.Storage.StorageComponent.ContainerId)
            bag.Comp.Taken.Add(args.Entity);
    }

    /// <summary>A thing that went from the bag to a hand may go straight back, and a weasel comes out for it.</summary>
    private void Rummage(Entity<CFWeaselBagComponent> bag)
    {
        var taken = new List<EntityUid>(bag.Comp.Taken);
        bag.Comp.Taken.Clear();
        foreach (var item in taken)
        {
            if (TerminatingOrDeleted(item)
                || !_containers.TryGetContainingContainer((item, null, null), out var container)
                || !_hands.IsHolding(container.Owner, item)
                || !_random.Prob(bag.Comp.Chance)
                || !_containers.TryGetContainer(bag, Content.Shared.Storage.StorageComponent.ContainerId, out var inside)
                || !_containers.Insert(item, inside))
            {
                continue;
            }

            var user = container.Owner;
            SpawnAtPosition(bag.Comp.Weasel, Transform(user).Coordinates);
            _popup.PopupEntity(Loc.GetString("cf-toy-weasel"), user, PopupType.Medium);
        }
    }

    [SubscribeLocalEvent]
    private void OnGlovesOn(Entity<CFCarelessGlovesComponent> gloves, ref ClothingGotEquippedEvent args)
    {
        EnsureComp<CFCarelessComponent>(args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnGlovesOff(Entity<CFCarelessGlovesComponent> gloves, ref ClothingGotUnequippedEvent args)
    {
        RemComp<CFCarelessComponent>(args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnTaken(Entity<CFCarelessComponent> ent, ref DidEquipHandEvent args)
    {
        if (!HasComp<VirtualItemComponent>(args.Equipped))
            ent.Comp.Taken.Add(args.Equipped);
    }

    private void Fumble(Entity<CFCarelessComponent> ent)
    {
        var taken = new List<EntityUid>(ent.Comp.Taken);
        ent.Comp.Taken.Clear();
        foreach (var item in taken)
        {
            if (TerminatingOrDeleted(item) || !_hands.IsHolding(ent.Owner, item) || _random.Next(1, 21) >= CFCarelessComponent.FlatDc)
                continue;

            if (!_hands.TryDrop(ent.Owner, item, checkActionBlocker: false))
                continue;

            var way = _random.NextAngle().ToVec() * CFCarelessComponent.FlingTiles;
            _throwing.TryThrow(item, way, 8f, ent);
            _popup.PopupEntity(Loc.GetString("cf-toy-careless", ("item", item)), ent, PopupType.Medium);
        }
    }

    #endregion
}
