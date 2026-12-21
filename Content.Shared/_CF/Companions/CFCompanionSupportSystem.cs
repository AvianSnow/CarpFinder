using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Companions;

public sealed partial class CFCompanionSupportSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private static readonly EntProtoId Support = "CFActCompanionSupport";

    public void Register(EntityUid master, EntityUid pet, CFCompanionSupport benefit)
    {
        var support = EnsureComp<CFCompanionSupportComponent>(master);
        if (support.Pet != pet)
            support.Until = TimeSpan.Zero;
        support.Pet = pet;
        support.Benefit = benefit;
        var features = EntityManager.System<CFCharacterFeatureSystem>();
        // Draw is offered per item in the animal's right-click menu.
        if (benefit.Aid == CFSupportAid.Draw)
            return;

        features.GrantAction(master, benefit.Aid switch
        {
            CFSupportAid.Spit => "CFActCamelSpit",
            CFSupportAid.Fetch => "CFActOozeFetch",
            _ => Support,
        });
        if (benefit.Aid == CFSupportAid.Beetle)
            features.GrantAction(master, "CFActBeetleShove");
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFCompanionSupportActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled || !_net.IsServer || !TryComp(args.Performer, out CFCompanionSupportComponent? support)
            || !CanSupport(args.Performer, support) || support.Until > _timing.CurTime
            || support.Benefit.Aid is CFSupportAid.Spit or CFSupportAid.Draw or CFSupportAid.Fetch
            || ent.Comp.Push && support.Benefit.Aid != CFSupportAid.Beetle
            || !_actions.TrySpendActions(support.Pet, 1))
            return;

        support.Until = _timing.CurTime + TimeSpan.FromSeconds(6);
        support.MovedFeet = 0f;
        support.Push = ent.Comp.Push;
        args.Handled = true;
    }

    public bool Helps(EntityUid user, CFSupportAid aid)
    {
        return TryComp(user, out CFCompanionSupportComponent? support) && support.Benefit.Aid == aid
            && support.Until > _timing.CurTime && CanSupport(user, support);
    }

    private bool CanSupport(EntityUid user, CFCompanionSupportComponent support)
    {
        var pet = support.Pet;
        return TryComp(pet, out CFCompanionComponent? ally) && ally.Summoner == user && _mobs.IsAlive(pet)
            && _sizes.InReach(user, pet, 60)
            && (!support.Benefit.Mounted || CompOrNull<BuckleComponent>(user)?.BuckledTo == pet);
    }

    [SubscribeLocalEvent]
    private void OnTurn(EntityUid uid, CFCompanionSupportComponent support, CFTurnRefilledEvent args)
    {
        support.Until = TimeSpan.Zero;
    }

    [SubscribeLocalEvent]
    private void OnMove(Entity<CFCompanionComponent> ent, ref MoveEvent args)
    {
        if (!_net.IsServer || args.OnlyRotation || !ent.Comp.Summoner.IsValid()
            || !TryComp(ent.Comp.Summoner, out CFCompanionSupportComponent? support)
            || support.Pet != ent.Owner || !support.Benefit.Charge || support.Until <= _timing.CurTime)
            return;

        var distance = (args.NewPosition.Position - args.OldPosition.Position).Length();
        if (args.ParentChanged || distance > 1.5f || CompOrNull<BuckleComponent>(ent.Comp.Summoner)?.BuckledTo != ent.Owner)
            support.MovedFeet = 0f;
        else
            support.MovedFeet += distance * CFMelee.FeetPerTile;
    }

    private CFCompanionSupportComponent? Active(EntityUid user, EntityUid target)
    {
        if (!TryComp(user, out CFCompanionSupportComponent? support) || support.Until <= _timing.CurTime
            || !CanSupport(user, support) || !support.Benefit.Charge && !_sizes.InReach(support.Pet, target)
            || support.Benefit.Prone && !_conditions.IsProne(target))
            return null;

        return support;
    }

    public int AttackBonus(EntityUid user, EntityUid target)
    {
        if (Active(user, target) is not { Benefit.AttackBonus: > 0 } support)
            return 0;

        if (support.Benefit.Once)
            support.Until = TimeSpan.Zero;
        return support.Benefit.AttackBonus;
    }

    public int ChargeDamage(EntityUid user, EntityUid target, int dice)
    {
        if (Active(user, target) is not { Benefit.Charge: true } support)
            return 0;

        var distance = support.MovedFeet;
        support.MovedFeet = 0f;
        return distance >= 9.99f ? 2 * dice : 0;
    }

    public void NoteHit(EntityUid user, EntityUid target, int damage)
    {
        if (Active(user, target) is not { } support || !_mobs.IsAlive(target))
            return;

        var benefit = support.Benefit;
        if (damage <= 0 && benefit.Die <= 0)
            return;

        if (benefit.Once)
            support.Until = TimeSpan.Zero;

        if (benefit.Aid == CFSupportAid.Beetle)
        {
            if (support.Push)
                _conditions.Push(user, target, 5);
            else
                _conditions.ApplyCondition(target, CFConditionKind.OffGuard, 1, 12f, user, 0);
        }

        if (benefit.Aid == CFSupportAid.Dander)
            _conditions.ApplyDander(target);

        if (benefit.Condition is { } condition)
            _conditions.ApplyCondition(target, condition, 1, benefit.Seconds, user, 0);

        var dice = benefit.Scales && Comp<CFCompanionComponent>(support.Pet).Advanced ? 2 : 1;
        if (benefit.BleedDie > 0)
            _bonuses.AddPersistent(target, "Bleed", dice, benefit.BleedDie, 0, user);

        if (benefit.DamageType is { } type && benefit.Die > 0)
        {
            var amount = 0;
            for (var i = 0; i < dice; i++)
                amount += _random.Next(1, benefit.Die + 1);
            EntityManager.System<CFEffectSystem>().DealDamage(user, target, amount, type.Id, critical: false);
        }
    }
}
