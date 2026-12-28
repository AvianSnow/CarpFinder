using Content.Shared.CF.Effects;
using Content.Shared.CF.Surfaces;
using Content.Shared.EntityTable;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared.CF.Spells;

/// <summary>
/// Prestidigitation's four tricks. The click is checked here, not before the menu opens.
/// </summary>
public sealed partial class CFPrestidigitationSystem : EntitySystem
{
    private const float CookTemperature = 420f;

    /// <summary>How long a thing Make conjures lasts before it fades.</summary>
    public static readonly TimeSpan MadeLifetime = TimeSpan.FromMinutes(5);

    private static readonly ProtoId<TagPrototype> RawTag = "Raw";
    private static readonly ProtoId<FlavorPrototype> MagicalFlavor = "cfMagical";
    private static readonly ProtoId<EntityTablePrototype> FunTable = "AllToysTable";
    private static readonly EntProtoId Sparkle = "PuddleSparkle";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private CFWetSystem _wet = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private EntityTableSystem _tables = default!;

    public bool TryTrick(EntityUid user, EntityUid target, byte trick)
    {
        switch ((CFPrestidigitationTrick) trick)
        {
            case CFPrestidigitationTrick.Food:
                return TryFood(user, target);
            case CFPrestidigitationTrick.Lift:
                return TryLift(user, target);
            case CFPrestidigitationTrick.Tidy:
                return TryTidy(user, target);
            default:
                return false;
        }
    }

    private bool TryFood(EntityUid user, EntityUid target)
    {
        if (!HasComp<EdibleComponent>(target))
        {
            Fail(user, "cf-spell-prestidigitation-food");
            return false;
        }

        if (!_net.IsServer)
            return true;

        var seasoning = EnsureComp<CFSpellSeasoningComponent>(target);
        Dirty(target, seasoning);

        var cooked = _tags.HasTag(target, RawTag) && HasComp<TemperatureComponent>(target);
        if (cooked)
            _temperature.SetCookedTemperature(target, CookTemperature);

        _popup.PopupEntity(
            Loc.GetString(cooked ? "cf-spell-prestidigitation-cooked" : "cf-spell-prestidigitation-flavoured"),
            user,
            user);
        return true;
    }

    private bool TryLift(EntityUid user, EntityUid target)
    {
        if (target == user || HasComp<MobStateComponent>(target))
        {
            Fail(user, "cf-spell-prestidigitation-mob");
            return false;
        }

        if (HasComp<StackComponent>(target))
        {
            Fail(user, "cf-spell-prestidigitation-stack");
            return false;
        }

        if (HasComp<ItemComponent>(target) && _hands.TryGetEmptyHand(user, out _)
            && _hands.TryPickupAnyHand(user, target, checkActionBlocker: false, animate: false))
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("cf-spell-prestidigitation-hand"), user, user);

            return true;
        }

        if (!_pulling.TryStartPull(user, target))
        {
            Fail(user, "cf-spell-prestidigitation-lift");
            return false;
        }

        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("cf-spell-prestidigitation-pull"), user, user);

        return true;
    }

    private bool TryTidy(EntityUid user, EntityUid target)
    {
        if (HasComp<CFWetComponent>(target))
        {
            PredictedSpawnAttachedTo(Sparkle, Transform(target).Coordinates);
            _wet.Dry(target);
            return true;
        }

        if (!HasComp<PuddleComponent>(target))
        {
            Fail(user, "cf-spell-prestidigitation-puddle");
            return false;
        }

        PredictedSpawnAttachedTo(Sparkle, Transform(target).Coordinates);
        QueueDel(target);

        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("cf-spell-prestidigitation-tidy"), user, user);

        return true;
    }

    [SubscribeLocalEvent]
    private void OnFlavor(Entity<CFSpellSeasoningComponent> ent, ref FlavorProfileModificationEvent args)
    {
        if (!ent.Comp.Magical)
            return;

        args.Flavors.Add(MagicalFlavor);
    }

    [SubscribeLocalEvent]
    private void OnTrick(Entity<CFPrestidigitationComponent> ent, ref CFModeTargetEvent args)
    {
        args.Handled = true;
        args.Success = TryTrick(args.User, args.Target, args.Mode);
    }

    [SubscribeLocalEvent]
    private void OnImmediate(Entity<CFPrestidigitationComponent> ent, ref CFModeImmediateCastEvent args)
    {
        if ((CFPrestidigitationTrick) args.Mode != CFPrestidigitationTrick.Make)
            return;

        args.Success = !_net.IsServer || TrySpawnFun(args.User);
    }

    private bool TrySpawnFun(EntityUid user)
    {
        if (!_prototypes.TryIndex(FunTable, out EntityTablePrototype? table))
            return false;

        var pick = _tables.GetFirstOrNull(table);
        if (pick == null)
            return false;

        // One made thing at a time: making another takes the last one away.
        var maker = EnsureComp<CFPrestidigitationMakerComponent>(user);
        if (maker.Made is { } old && !TerminatingOrDeleted(old))
            QueueDel(old);

        var spawned = SpawnAttachedTo(pick.Value, Transform(user).Coordinates);
        EnsureComp<CFConjuredItemComponent>(spawned);
        EnsureComp<TimedDespawnComponent>(spawned).Lifetime = (float) MadeLifetime.TotalSeconds;
        maker.Made = spawned;

        var held = _hands.TryPickupAnyHand(user, spawned, checkActionBlocker: false, animate: false);
        _popup.PopupEntity(
            Loc.GetString(held ? "cf-spell-prestidigitation-made" : "cf-spell-prestidigitation-made-ground"),
            user,
            user);
        return true;
    }

    private void Fail(EntityUid user, string message)
    {
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString(message), user, user);
    }
}

/// <summary>
/// Marks the prestidigitation action. Its <c>CFModeChoice</c> values are <see cref="CFPrestidigitationTrick"/>.
/// </summary>
[RegisterComponent]
public sealed partial class CFPrestidigitationComponent : Component
{
}

/// <summary>On a caster: the one thing their Prestidigitation's Make last conjured, taken away when they make another.</summary>
[RegisterComponent]
public sealed partial class CFPrestidigitationMakerComponent : Component
{
    [DataField]
    public EntityUid? Made;
}

/// <summary>A thing Prestidigitation made. It fades after a while, and nobody buys it.</summary>
[RegisterComponent]
public sealed partial class CFConjuredItemComponent : Component
{
}
