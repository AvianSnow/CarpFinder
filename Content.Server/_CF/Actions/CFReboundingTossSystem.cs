using System.Numerics;
using Content.Server.Hands.Systems;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Character;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stacks;
using Content.Shared.Throwing;
using Content.Shared.Wieldable.Components;

namespace Content.Server.CF.Actions;

public sealed partial class CFReboundingTossSystem : EntitySystem
{
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private bool CanLaunch(EntityUid user, EntityUid target, out EntityUid weapon)
    {
        weapon = default;
        if (!_pool.CanFlourish(user) || !_pool.CanAffordActions(user, 2)
            || !_mobs.IsAlive(user) || !_mobs.IsAlive(target) || !_factions.CanHarm(user, target)
            || !HasComp<CFAbilityScoreComponent>(user) || !HasComp<CFCombatantComponent>(user)
            || !TryComp(target, out CFCombatantComponent? foe) || foe.CurrentHp <= 0
            || _conditions.CannotActHostile(user) || _conditions.IsCharmedAgainst(user, target)
            || _conditions.Has(user, CFConditionKind.Restrained) || HasComp<CFBattleFormComponent>(user)
            || EntityManager.System<CFStanceSystem>().Current(user)?.OnlyStanceStrikes == true
            || !_hands.TryGetActiveItem(user, out var item) || !TryComp(item, out CFWeaponComponent? held)
            || held.Hands == CFWeaponHands.Two && CompOrNull<WieldableComponent>(item)?.Wielded != true
            || HasComp<ThrownItemComponent>(item) || HasComp<CFReboundingFlightComponent>(item)
            || CompOrNull<StackComponent>(item) is { Count: > 1, ThrowIndividually: true }
            || _weapons.ThrownIncrement(item.Value) <= 0)
            return false;

        weapon = item.Value;
        var origin = _transform.GetMapCoordinates(user);
        var end = _transform.GetMapCoordinates(target);
        var range = _weapons.ThrowRange(weapon, 0f);
        var distance = Vector2.DistanceSquared(origin.Position, end.Position);
        return origin.MapId == end.MapId && distance > 0 && distance <= range * range
            && _interaction.InRangeUnobstructed(user, target, range);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFReboundingTossComponent> ent, ref ActionAttemptEvent args)
    {
        if (args.Cancelled || args.Target is not { } target || CanLaunch(args.User, target, out _))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-rebounding-toss-invalid");
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFReboundingTossComponent> ent, ref CFActivityTargetEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !CanLaunch(user, args.Target, out var weapon))
            return;

        // Hands may cancel the throw or fail to drop the weapon. Only pay for a verified flight.
        var flight = EnsureComp<CFReboundingFlightComponent>(weapon);
        flight.Thrower = user;
        flight.MapPenalty = _pool.MapPenalty(user, _weapons.Traits(weapon).Agile);
        try
        {
            args.Handled = _hands.ThrowHeldItem(user, Transform(args.Target).Coordinates)
                && CompOrNull<ThrownItemComponent>(weapon)?.Thrower == user;
        }
        finally
        {
            if (!args.Handled)
                RemComp<CFReboundingFlightComponent>(weapon);
        }
    }
}
