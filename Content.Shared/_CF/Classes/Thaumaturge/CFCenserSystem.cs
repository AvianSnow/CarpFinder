using System.Linq;
using System.Numerics;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

[RegisterComponent]
public sealed partial class CFCenserComponent : Component { }

/// <summary>Cooldowns belong to the user, so changing hands or switching censers cannot reset them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFCenserUserComponent : Component
{
    [AutoNetworkedField] public int RadiusFeet = 10;
    [AutoNetworkedField] public TimeSpan ThickUntil;
    public TimeSpan RelightAt;
    public TimeSpan SwingAt;
    public EntityUid? Smoke;
    public int ShownRadius;
    public bool ShownThick;
    public readonly Dictionary<EntityUid, TimeSpan> Checked = new();
    public TimeSpan CleanupAt;
}

/// <summary>Smoke follows its bearer. Its penalties depend on the target of each check.</summary>
public sealed partial class CFCenserSystem : EntitySystem
{
    private static readonly HashSet<ProtoId<CFTraitPrototype>> Poison = new() { "Poison", "Inhaled" };
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private bool Adept(EntityUid uid) => CompOrNull<CFCombatOptionsComponent>(uid)?.AdeptImplement == CFImplementKind.Censer;

    private bool Lit(EntityUid uid, CFCenserUserComponent censer)
    {
        return censer.RadiusFeet > 0 && _mobs.IsAlive(uid) && _implements.IsHolding(uid, CFImplementKind.Censer);
    }

    private bool Contains(EntityUid owner, CFCenserUserComponent censer, EntityUid target)
    {
        return Lit(owner, censer) && (owner == target ||
            _interaction.InRangeUnobstructed(owner, target, censer.RadiusFeet / CFMelee.FeetPerTile));
    }

    public bool InSmoke(EntityUid target, bool thick = false)
    {
        var query = EntityQueryEnumerator<CFCenserUserComponent>();
        while (query.MoveNext(out var uid, out var censer))
        {
            if ((!thick || censer.ThickUntil > _timing.CurTime) && Contains(uid, censer, target))
                return true;
        }

        return false;
    }

    public bool Conceals(EntityUid observer, EntityUid target)
    {
        return observer != target && (InSmoke(target, true) || InSmoke(observer, true));
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFCenserComponent> item, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !_implements.OnPerson(user).Contains(item.Owner)
            || !TryComp(user, out CFCenserUserComponent? censer))
            return;

        args.Verbs.Add(new Verb { Text = Loc.GetString("cf-censer-thicken"), Act = () => Swing(user) });

        var max = Adept(user) ? 20 : 10;
        for (var feet = 0; feet <= max; feet = feet == 0 ? 10 : feet + 5)
        {
            if (feet == censer.RadiusFeet)
                continue;

            var size = feet;
            args.Verbs.Add(new Verb
            {
                Text = size == 0 ? Loc.GetString("cf-censer-out") : Loc.GetString("cf-censer-light", ("feet", size)),
                Act = () => SetRadius(user, size),
            });
        }
    }

    public bool SetRadius(EntityUid user, int feet)
    {
        if (!_net.IsServer || !TryComp(user, out CFCenserUserComponent? censer)
            || !_implements.IsHolding(user, CFImplementKind.Censer)
            || feet == censer.RadiusFeet || feet is not (0 or 10 or 15 or 20) || feet > 10 && !Adept(user))
            return false;

        if (censer.RelightAt > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("cf-censer-wait"), user, user);
            return false;
        }

        censer.RadiusFeet = feet;
        censer.RelightAt = _timing.CurTime + Round;
        if (feet == 0)
            censer.ThickUntil = TimeSpan.Zero;
        Dirty(user, censer);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<CFCenserComponent> item, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<CFCenserUserComponent>(args.User))
            return;

        args.Handled = true;
        Swing(args.User);
    }

    public bool Swing(EntityUid user)
    {
        if (!_net.IsServer || !TryComp(user, out CFCenserUserComponent? censer) || !Lit(user, censer))
            return false;

        if (censer.SwingAt > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("cf-censer-cooldown"), user, user);
            return false;
        }

        if (!_actions.TrySpendActions(user, 1))
            return false;

        censer.SwingAt = _timing.CurTime + TimeSpan.FromMinutes(10);
        censer.ThickUntil = _timing.CurTime + Round;
        Dirty(user, censer);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnCast(Entity<CFCombatantComponent> caster, ref CFSpellCastEvent args)
    {
        BreatheSmoke(caster.Owner);
    }

    [SubscribeLocalEvent]
    private void OnAction(Entity<CFTraitComponent> action, ref ActionPerformedEvent args)
    {
        if (action.Comp.HasTrait("Linguistic"))
            BreatheSmoke(args.Performer);
    }

    private void BreatheSmoke(EntityUid actor)
    {
        if (!_net.IsServer || !HasComp<CFCombatantComponent>(actor) || _conditions.IsImmuneToTraits(actor, Poison))
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFCenserUserComponent>();
        while (query.MoveNext(out var owner, out var censer))
        {
            if (!Adept(owner) || censer.Checked.GetValueOrDefault(actor) > now
                || !Contains(owner, censer, actor) || !_factions.CanHarm(owner, actor))
                continue;

            censer.Checked[actor] = now + Round;
            var dc = CFCasting.ClassDc(_prototypes, CompOrNull<CFCombatantComponent>(owner),
                CompOrNull<CFAbilityScoreComponent>(owner)).Dc;
            var exploited = CompOrNull<CFCombatOptionsComponent>(owner)?.Exploited == actor;
            var penalty = exploited ? ExtraPenalty(actor, CFBonusStat.Saves, CFBonusType.Status, CFBonusStat.Fortitude) : 0;
            var degree = _conditions.RollDefense(actor, CFDefenseType.Fortitude, dc - penalty, out _, Poison, owner);
            if (!degree.IsSuccess())
            {
                _conditions.ApplyCondition(actor, CFConditionKind.Sickened,
                    degree == CFDegree.CriticalFailure ? 2 : 1, 60f, owner, dc);
            }
        }
    }

    /// <summary>A penalty of one adds nothing if a penalty of its type already applies.</summary>
    private int ExtraPenalty(EntityUid actor, CFBonusStat stat, CFBonusType type, CFBonusStat? also = null)
    {
        if (!TryComp(actor, out CFBonusesComponent? bonuses))
            return -1;

        foreach (var bonus in bonuses.Bonuses)
        {
            if ((bonus.Stat == stat || bonus.Stat == also) && bonus.Type == type && bonus.Value < 0
                && (bonus.Trait == null || type == CFBonusType.Status && Poison.Contains(bonus.Trait.Value)))
                return 0;
        }

        return -1;
    }

    public int PerceptionPenalty(EntityUid observer, EntityUid target)
    {
        return InSmoke(target) ? ExtraPenalty(observer, CFBonusStat.Perception, CFBonusType.Circumstance) : 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFCenserUserComponent>();
        while (query.MoveNext(out var uid, out var censer))
        {
            if (censer.Checked.Count != 0 && now >= censer.CleanupAt)
            {
                foreach (var (target, until) in censer.Checked)
                {
                    if (until <= now)
                        censer.Checked.Remove(target);
                }

                censer.CleanupAt = now + Round;
            }

            var radius = Lit(uid, censer) ? censer.RadiusFeet : 0;
            var thick = radius > 0 && censer.ThickUntil > now;
            if (radius == censer.ShownRadius && thick == censer.ShownThick && (radius == 0 || Exists(censer.Smoke)))
                continue;

            if (Exists(censer.Smoke))
                QueueDel(censer.Smoke);
            censer.ShownRadius = radius;
            censer.ShownThick = thick;
            censer.Smoke = radius == 0 ? null : SpawnAttachedTo($"CFCenserSmoke{radius}{(thick ? "Thick" : "")}",
                new EntityCoordinates(uid, Vector2.Zero));
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFCenserUserComponent> owner, ref ComponentShutdown args)
    {
        if (_net.IsServer && Exists(owner.Comp.Smoke))
            QueueDel(owner.Comp.Smoke);
    }
}
