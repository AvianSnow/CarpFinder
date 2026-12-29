using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Chasm;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

/// <summary>The second image of a Thaumaturge. It has no life of its own: see <see cref="CFMirrorSystem.Real"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CFMirrorImageComponent : Component
{
    [AutoNetworkedField] public EntityUid Original;
}

/// <summary>A Thaumaturge whose Mirror's Reflection is up.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFMirrorUserComponent : Component
{
    [AutoNetworkedField] public EntityUid Image;
    public TimeSpan Until;
    /// <summary>Where the user stood and where the image was put, both against the deck they are on.</summary>
    public EntityCoordinates From;

    public EntityCoordinates Spot;
    public TimeSpan HitImageAt = TimeSpan.MinValue;
}

[RegisterComponent]
public sealed partial class CFMirrorReflectionComponent : Component { }

public sealed partial class CFMirrorReflectionEvent : WorldTargetActionEvent;

/// <summary>
/// Mirror's Reflection: an image of the user in another spot for 6 seconds. They are treated as being in both, so
/// whatever harms the image harms them, and a Strike may come from either. Walking off, falling or a second use of
/// the action ends it, the last by moving the user into the image's spot.
/// </summary>
public sealed partial class CFMirrorSystem : EntitySystem
{
    public const float RangeTiles = 3.2f;
    private const float MovedTiles = 0.5f;
    private const float ShatterTiles = 1.5f;
    private static readonly TimeSpan Lasts = TimeSpan.FromSeconds(6);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private CFConditionSystem _conditions = default!;

    public EntityUid? ImageOf(EntityUid user)
    {
        return TryComp(user, out CFMirrorUserComponent? mirror) && !TerminatingOrDeleted(mirror.Image)
            ? mirror.Image
            : null;
    }

    /// <summary>
    /// Whom harm aimed at <paramref name="uid"/> falls on: an image's owner, or the creature itself. Anything that
    /// writes harm onto a creature asks this first.
    /// </summary>
    public EntityUid Real(EntityUid uid)
    {
        if (!TryComp(uid, out CFMirrorImageComponent? image) || !TryComp(image.Original, out CFMirrorUserComponent? mirror))
            return uid;

        mirror.HitImageAt = _timing.CurTime;
        return image.Original;
    }

    /// <summary>Whether the user's image has the target in reach, so a Strike can come from there.</summary>
    public bool Reaches(EntityUid user, EntityUid target, int feet)
    {
        return ImageOf(user) is { } image && image != target && _sizes.InReach(image, target, feet);
    }

    /// <summary>Open floor the user can see to: never a way through a wall, a locked door or over a drop.</summary>
    public bool CanStand(EntityUid user, EntityCoordinates at, float range = RangeTiles + MovedTiles)
    {
        if (!_interaction.InRangeUnobstructed(user, at, range)
            || _turf.GetTileRef(at) is not { } tile || tile.Tile.IsEmpty
            || _turf.IsTileBlocked(tile, CollisionGroup.Impassable | CollisionGroup.MidImpassable)
            || !TryComp(tile.GridUid, out MapGridComponent? grid))
        {
            return false;
        }

        var anchored = _maps.GetAnchoredEntities(tile.GridUid, grid, tile.GridIndices);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<ChasmComponent>(uid))
                return false;
        }

        return true;
    }

    public bool TryReflect(EntityUid user, EntityCoordinates at)
    {
        if (!_net.IsServer || ImageOf(user) != null || !_implements.IsHolding(user, CFImplementKind.Mirror))
            return false;

        var from = _transform.GetMapCoordinates(user);
        var to = _transform.ToMapCoordinates(at);
        if (from.MapId != to.MapId || (to.Position - from.Position).Length() > RangeTiles || !CanStand(user, at))
            return false;

        if (!_actions.TrySpendActions(user, 1))
            return false;

        var image = SpawnAttachedTo("CFMirrorImage", at);
        RemComp<PullableComponent>(image);
        var comp = EnsureComp<CFMirrorImageComponent>(image);
        comp.Original = user;
        Dirty(image, comp);
        _meta.SetEntityName(image, Name(user));

        var mirror = EnsureComp<CFMirrorUserComponent>(user);
        mirror.Image = image;
        mirror.Until = _timing.CurTime + Lasts;
        mirror.From = Transform(user).Coordinates;
        mirror.Spot = Transform(image).Coordinates;
        Dirty(user, mirror);
        _audio.PlayPvs(new SoundCollectionSpecifier("GlassCrack"), image);
        return true;
    }

    public bool TrySwap(EntityUid user)
    {
        // No slipping a grab, and no stepping through what has shut since.
        if (!_net.IsServer || ImageOf(user) == null || !TryComp(user, out CFMirrorUserComponent? mirror)
            || _conditions.Has(user, CFConditionKind.Immobilized) || !CanStand(user, mirror.Spot)
            || !_actions.TrySpendActions(user, 1))
        {
            return false;
        }

        _transform.SetCoordinates(user, mirror.Spot);
        End(user);
        return true;
    }

    public void End(EntityUid user)
    {
        if (!_net.IsServer || !TryComp(user, out CFMirrorUserComponent? mirror))
            return;

        if (!TerminatingOrDeleted(mirror.Image))
            QueueDel(mirror.Image);

        RemComp<CFMirrorUserComponent>(user);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFMirrorUserComponent>();
        while (query.MoveNext(out var uid, out var mirror))
        {
            if (now >= mirror.Until || !_mobs.IsAlive(uid) || TerminatingOrDeleted(mirror.Image)
                || Away(uid, mirror.From, MovedTiles))
            {
                End(uid);
                continue;
            }

            // An image is not a thing to be shoved or dragged about.
            if (Away(mirror.Image, mirror.Spot, 0.05f))
                _transform.SetCoordinates(mirror.Image, mirror.Spot);
        }
    }

    private bool Away(EntityUid uid, EntityCoordinates from, float tiles)
    {
        var xform = Transform(uid);
        return xform.ParentUid != from.EntityId || (xform.LocalPosition - from.Position).Length() > tiles;
    }

    [SubscribeLocalEvent]
    private void OnReflect(Entity<CFMirrorReflectionComponent> ent, ref CFMirrorReflectionEvent args)
    {
        if (args.Handled)
            return;

        var user = args.Performer;
        args.Handled = ImageOf(user) != null ? TrySwap(user) : TryReflect(user, args.Target);
        if (!args.Handled && _net.IsServer)
            _popup.PopupEntity(Loc.GetString("cf-mirror-cannot"), user, user);
    }

    // The adept's image shatters when an enemy beside either spot hurts its owner. A free action, so no reaction.
    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFMirrorUserComponent> ent, ref CFDamagedEvent args)
    {
        if (!_net.IsServer || args.Amount <= 0 || args.Source == ent.Owner || ImageOf(ent) is not { } image
            || CompOrNull<CFCombatOptionsComponent>(ent)?.AdeptImplement != CFImplementKind.Mirror
            || !_effects.Adjacent(args.Source, ent) && !_effects.Adjacent(args.Source, image))
            return;

        var atImage = ent.Comp.HitImageAt == _timing.CurTime;
        var level = CompOrNull<CFCombatantComponent>(ent)?.Level ?? 1;
        var damage = Math.Min(2 + level / 2, args.Amount);
        var burst = Transform(image).Coordinates;
        var centre = _transform.GetMapCoordinates(image);
        if (atImage)
            _transform.SetCoordinates(ent, burst);

        End(ent);
        _audio.PlayPvs(new SoundCollectionSpecifier("GlassBreak"), ent);

        foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(burst, ShatterTiles + 1f))
        {
            if (uid == ent.Owner || uid == image || !_mobs.IsAlive(uid)
                || (_transform.GetWorldPosition(uid) - centre.Position).Length() > ShatterTiles)
                continue;

            _effects.DealDamage(ent, uid, damage, "Slashing", critical: false, area: true);
        }
    }

    [SubscribeLocalEvent]
    private void OnImageDamage(Entity<CFMirrorImageComponent> ent, ref BeforeDamageChangedEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnUserTerminating(Entity<CFMirrorUserComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsServer && !TerminatingOrDeleted(ent.Comp.Image))
            QueueDel(ent.Comp.Image);
    }
}
