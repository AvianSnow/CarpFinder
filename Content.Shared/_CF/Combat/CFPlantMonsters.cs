using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFLeshyComponent : Component
{
    [DataField] public bool Fungus;
    [DataField, AutoNetworkedField] public bool Rooted;
}

[Serializable, NetSerializable]
public enum CFLeshyVisuals : byte
{
    Rooted,
}

[RegisterComponent]
public sealed partial class CFLeshyShapeActionComponent : Component;

[RegisterComponent]
public sealed partial class CFYellowMuskCreeperComponent : Component;

[RegisterComponent]
public sealed partial class CFYellowMuskThrallComponent : Component
{
    public EntityUid? ParentCreeper;
    public bool Extended;
}

[RegisterComponent]
public sealed partial class CFBoreIntoBrainComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class CFPollenDrawComponent : Component;

[RegisterComponent]
public sealed partial class CFPollenExposureComponent : Component
{
    public EntityUid Creeper;
    public int Dc;
    public bool Repeat;
    public TimeSpan NextStep;
    public int StrideFeet;
    public TimeSpan Next;
    public TimeSpan ImmuneUntil;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSporeVisionComponent : Component
{
    [DataField, AutoNetworkedField] public int Feet;
}

public sealed partial class CFEnsnareEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFPlantMonsterSystem>().Ensnare(args.User, target);
    }
}

public sealed partial class CFSporeEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFPlantMonsterSystem>().Spores(args.User, target);
    }
}

public sealed partial class CFPollenEffect : CFEffect
{
    [DataField(required: true)] public int Dc;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFPlantMonsterSystem>().Pollen(args.User, target, Dc);
    }
}

public sealed partial class CFPlantMonsterSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFMonsterAttackSystem _attacks = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFAreaFillSystem _fill = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly HashSet<ProtoId<CFTraitPrototype>> Poison = new() { "Poison" };
    private static readonly HashSet<ProtoId<CFTraitPrototype>> PollenTraits = new() { "Poison", "Mental" };
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);

    [SubscribeLocalEvent]
    private void OnShape(Entity<CFLeshyShapeActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled || !TryComp(args.Performer, out CFLeshyComponent? leshy))
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        SetRooted(args.Performer, leshy, !leshy.Rooted);
        _popup.PopupEntity(Loc.GetString(leshy.Rooted ? "cf-leshy-rooted" : "cf-leshy-mobile"), args.Performer, args.Performer);
    }

    private void SetRooted(EntityUid uid, CFLeshyComponent leshy, bool rooted)
    {
        leshy.Rooted = rooted;
        Dirty(uid, leshy);
        _blocker.UpdateCanMove(uid);
        _appearance.SetData(uid, CFLeshyVisuals.Rooted, rooted);
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFLeshyComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Rooted)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnAttack(Entity<CFLeshyComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.Rooted)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnState(MobStateChangedEvent args)
    {
        if (!_net.IsServer || args.NewMobState != MobState.Dead || !TryComp(args.Target, out CFLeshyComponent? leshy))
            return;

        var source = args.Target;
        if (leshy.Rooted)
            SetRooted(source, leshy, false);

        var here = _transform.GetMapCoordinates(source);
        foreach (var other in _lookup.GetEntitiesInRange<CFTraitComponent>(here, 6f))
        {
            if (other.Owner == source || !other.Comp.HasTrait(leshy.Fungus ? "Fungus" : "Plant")
                || !HasComp<CFCombatantComponent>(other) || _mobs.IsDead(other)
                || (_transform.GetMapCoordinates(other).Position - here.Position).LengthSquared() > 36f
                || !_effects.CanReachCreature(source, here, other))
                continue;

            _effects.Heal(source, other, _effects.Roll(leshy.Fungus ? 2 : 1, 8, 0));
        }

        _fill.Splash(source, source, here, CFAreaShape.Emanation, 30,
            new CFFill { Tile = leshy.Fungus ? "CFFungusGrowth" : "CFGourdGrowth" });
    }

    public void Ensnare(EntityUid source, EntityUid target)
    {
        var degree = _conditions.RollDefense(target, CFDefenseType.Reflex, 17, out _, source: source);
        if (degree.IsSuccess())
            return;

        var critical = degree == CFDegree.CriticalFailure;
        _bonuses.AddBonus(target, CFBonusStat.Speed, CFBonusType.Status, -10, critical ? 60 : 6);
        if (critical)
            _conditions.ApplyCondition(target, CFConditionKind.Immobilized, 1, 6f, source, 17);
    }

    public void Spores(EntityUid source, EntityUid target)
    {
        if (CompOrNull<CFTraitComponent>(target)?.HasTrait("Fungus") == true || _conditions.IsImmuneToTraits(target, Poison))
            return;

        var degree = _conditions.RollDefense(target, CFDefenseType.Fortitude, 16, out _, Poison, source);
        if (degree.IsSuccess())
            return;

        _bonuses.AddPersistent(target, "Poison", 0, 0, 1, source);
        var sight = EnsureComp<CFSporeVisionComponent>(target);
        sight.Feet = degree == CFDegree.CriticalFailure || sight.Feet == 10 ? 10 : 20;
        Dirty(target, sight);
    }

    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFYellowMuskThrallComponent> ent, ref CFDamagedEvent args)
    {
        if (!_net.IsServer || args.Amount <= 0 || ent.Comp.Extended
            || CompOrNull<CFCombatantComponent>(ent)?.CurrentHp is not (>= 1 and <= 4)
            || !TryComp(ent, out CFMonsterAttacksComponent? attacks) || attacks.Attacks.Count == 0)
            return;

        ent.Comp.Extended = true;
        attacks.Attacks[0].ReachFeet = 10;
        Dirty(ent.Owner, attacks);
        _attacks.Select((ent.Owner, attacks), 0);
        _popup.PopupEntity(Loc.GetString("cf-thrall-limbs"), ent);
    }

    private EntityUid? Parent(EntityUid source)
    {
        if (HasComp<CFYellowMuskCreeperComponent>(source))
            return source;
        if (!TryComp(source, out CFYellowMuskThrallComponent? thrall) || HasComp<CFSummonedComponent>(source))
            return null;
        if (thrall.ParentCreeper != null)
            return thrall.ParentCreeper;

        var here = _transform.GetMapCoordinates(source);
        var closest = float.MaxValue;
        foreach (var other in _lookup.GetEntitiesInRange<CFYellowMuskCreeperComponent>(here, 12f))
        {
            var distance = (_transform.GetMapCoordinates(other).Position - here.Position).LengthSquared();
            if (distance >= closest || !_mobs.IsAlive(other) || _factions.CanHarm(source, other))
                continue;

            closest = distance;
            thrall.ParentCreeper = other.Owner;
        }

        return thrall.ParentCreeper;
    }

    [SubscribeLocalEvent]
    private void OnDrawStart(Entity<CFPollenDrawComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnDrawEnd(Entity<CFPollenDrawComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnPollenMove(Entity<CFPollenDrawComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnPollenAttack(Entity<CFPollenDrawComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    public void Pollen(EntityUid source, EntityUid target, int dc)
    {
        if (Parent(source) is not { } creeper || !Exists(creeper) || !_mobs.IsAlive(creeper)
            || _conditions.IsImmuneToTraits(target, PollenTraits))
            return;

        var exposure = EnsureComp<CFPollenExposureComponent>(target);
        if (exposure.ImmuneUntil > _timing.CurTime)
            return;

        var degree = _conditions.MentalControlResult(target,
            _conditions.RollDefense(target, CFDefenseType.Will, dc, out _, PollenTraits, creeper));
        if (degree.IsSuccess())
        {
            if (exposure.Creeper.IsValid())
                _conditions.EndCondition(target, CFConditionKind.Fascinated);
            exposure.ImmuneUntil = _timing.CurTime + EntityManager.System<Content.Shared.CF.Afflictions.CFAfflictionSystem>().WorldTime(1440);
            return;
        }

        exposure.ImmuneUntil = default;
        exposure.Creeper = creeper;
        exposure.Dc = dc;
        exposure.Repeat = degree == CFDegree.CriticalFailure;
        exposure.Next = _timing.CurTime + Round;
        _conditions.ApplyCondition(target, CFConditionKind.Fascinated, 1, exposure.Repeat ? 86400f : 6f, creeper, dc);
        if (_conditions.Has(target, CFConditionKind.Fascinated))
            EnsureComp<CFPollenDrawComponent>(target);
        exposure.NextStep = _timing.CurTime;
        exposure.StrideFeet = 0;
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var vision = EntityQueryEnumerator<CFSporeVisionComponent>();
        while (vision.MoveNext(out var uid, out _))
        {
            if (!_bonuses.HasPersistent(uid, "Poison"))
                RemCompDeferred<CFSporeVisionComponent>(uid);
        }

        var query = EntityQueryEnumerator<CFPollenExposureComponent>();
        while (query.MoveNext(out var target, out var pollen))
        {
            if (pollen.ImmuneUntil > _timing.CurTime)
            {
                if (HasComp<CFPollenDrawComponent>(target))
                    RemCompDeferred<CFPollenDrawComponent>(target);
                continue;
            }
            if (pollen.ImmuneUntil != TimeSpan.Zero)
            {
                RemCompDeferred<CFPollenExposureComponent>(target);
                continue;
            }
            if (!Exists(pollen.Creeper) || !_mobs.IsAlive(pollen.Creeper) || !_mobs.IsAlive(target)
                || Transform(target).MapID != Transform(pollen.Creeper).MapID || !_conditions.Has(target, CFConditionKind.Fascinated))
            {
                _conditions.EndCondition(target, CFConditionKind.Fascinated);
                RemCompDeferred<CFPollenDrawComponent>(target);
                RemCompDeferred<CFPollenExposureComponent>(target);
                continue;
            }

            if (_timing.CurTime < pollen.Next || !pollen.Repeat)
                continue;
            pollen.Next += Round;
            if (_conditions.RollDefense(target, CFDefenseType.Will, pollen.Dc, out _, PollenTraits, pollen.Creeper).IsSuccess())
            {
                _conditions.EndCondition(target, CFConditionKind.Fascinated);
                pollen.ImmuneUntil = _timing.CurTime + EntityManager.System<Content.Shared.CF.Afflictions.CFAfflictionSystem>().WorldTime(1440);
            }
        }
    }
}
