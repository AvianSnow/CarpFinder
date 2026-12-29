using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Content.Shared.CF.ZLevels.Void;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.CF.ZLevels.Flight;

/// <summary>
/// A fly Speed for a while, from an item or a potion: across holes, chasms and open sky, as the Flying trait allows.
/// It lasts for as long as the component is there: <see cref="CFBorrowedFlightSystem"/> takes it off when it is over and sees that nobody is dropped by it running out.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class CFBorrowedFlightComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField]
    public int Feet;

    /// <summary>Drawn on the flyer's back meanwhile, one layer each.</summary>
    [DataField, AutoNetworkedField]
    public List<SpriteSpecifier.Rsi> Wings = new();

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>Server only: the worn item it comes from. Taking that off ends it.</summary>
    [ViewVariables]
    public EntityUid? Item;

    /// <summary>Server only: it comes with a battle form, and ends as that does.</summary>
    [ViewVariables]
    public bool WithForm;

    [ViewVariables]
    public bool Warned;
}

/// <summary>Gives, watches and ends a <see cref="CFBorrowedFlightComponent"/>.</summary>
public sealed partial class CFBorrowedFlightSystem : EntitySystem
{
    /// <summary>How long before the end the flyer is told.</summary>
    public static readonly TimeSpan Warning = TimeSpan.FromSeconds(6);

    /// <summary>How far, in feet, the last of it carries a flyer who is over nothing when it ends.</summary>
    public const float GlideFeet = 60f;

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFCreatureFlightSystem _flight = default!;
    [Dependency] private CFVoidSystem _void = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<EntityUid> _ending = new();

    public void Give(
        EntityUid uid,
        int feet,
        float seconds,
        EntityUid? item = null,
        List<SpriteSpecifier.Rsi>? wings = null,
        Color? color = null,
        bool withForm = false)
    {
        if (!_net.IsServer)
            return;

        var flight = EnsureComp<CFBorrowedFlightComponent>(uid);
        flight.Until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        flight.Feet = feet;
        flight.Item = item;
        flight.Wings = wings ?? new List<SpriteSpecifier.Rsi>();
        flight.Color = color ?? Color.White;
        flight.WithForm = withForm;
        flight.Warned = false;
        Dirty(uid, flight);
    }

    /// <summary>Ends it. Whoever is over nothing then is carried to the nearest floor in reach, if there is any.</summary>
    public void End(EntityUid uid)
    {
        if (!HasComp<CFBorrowedFlightComponent>(uid))
            return;

        var xform = Transform(uid);
        var over = _flight.OverGap(uid, xform);
        RemComp<CFBorrowedFlightComponent>(uid);

        // Wings of its own, or out cold and falling already.
        if (!over || _flight.CanFly(uid) || _mobs.IsIncapacitated(uid))
        {
            _popup.PopupEntity(Loc.GetString("cf-flight-ends"), uid, uid);
            return;
        }

        if (_void.FindLedge(uid, xform, GlideFeet) is not { } floor)
        {
            _popup.PopupEntity(Loc.GetString("cf-flight-ends"), uid, uid, PopupType.LargeCaution);
            return;
        }

        _transform.SetCoordinates(uid, floor);
        if (TryComp(uid, out PhysicsComponent? body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        _popup.PopupEntity(Loc.GetString("cf-flight-glides"), uid, uid, PopupType.Medium);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        _ending.Clear();
        var query = EntityQueryEnumerator<CFBorrowedFlightComponent>();
        while (query.MoveNext(out var uid, out var flight))
        {
            if (now >= flight.Until
                || flight.WithForm && !HasComp<CFBattleFormComponent>(uid)
                || !CFWornMagicComponent.StillWorn(EntityManager, flight.Item, uid))
            {
                _ending.Add(uid);
                continue;
            }

            if (flight.Warned || flight.Until - now > Warning)
                continue;

            flight.Warned = true;
            _popup.PopupEntity(Loc.GetString("cf-flight-soon"), uid, uid, PopupType.LargeCaution);
        }

        foreach (var uid in _ending)
        {
            End(uid);
        }
    }
}

/// <summary>The user flies for a while. With the action of a worn item, taking the item off ends it.</summary>
public sealed partial class CFFlightEffect : CFEffect
{
    [DataField]
    public int Feet = 30;

    [DataField]
    public float DurationSeconds = 600f;

    [DataField]
    public List<SpriteSpecifier.Rsi> Wings = new();

    [DataField]
    public Color Color = Color.White;

    /// <summary>It ends with the battle form the same action gives. List it after that effect.</summary>
    [DataField]
    public bool WithForm;

    [DataField]
    public List<byte> OnlyModes = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.ModeFits(OnlyModes))
        {
            entities.System<CFBorrowedFlightSystem>().Give(args.User, Feet, DurationSeconds,
                CFWornMagicComponent.ItemOf(entities, args.Source), Wings, Color, WithForm);
        }
    }
}

/// <summary>The user takes one battle form, by name, without a spell (the Cloak of the Bat).</summary>
public sealed partial class CFBattleFormEffect : CFEffect
{
    [DataField(required: true)]
    public CFBattleFormOption Form = new();

    [DataField]
    public List<byte> OnlyModes = new();

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.ModeFits(OnlyModes))
        {
            entities.System<CFBattleFormSystem>().Apply(args.User, new CFBattleFormSpellComponent(), Form,
                spellName: entities.GetComponent<MetaDataComponent>(args.Source).EntityName);
        }
    }
}
