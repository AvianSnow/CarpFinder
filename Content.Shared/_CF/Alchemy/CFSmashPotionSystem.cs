using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// Thrown potions (<see cref="CFSmashPotionComponent"/>) and the puddles they leave
/// (<see cref="CFHealingPuddleComponent"/>). Server only.
/// </summary>
public sealed partial class CFSmashPotionSystem : EntitySystem
{
    /// <summary>The liquid every healing potion spills.</summary>
    private static readonly ProtoId<ReagentPrototype> HealingDraught = "CFHealingDraught";

    private static readonly TimeSpan PuddleLasts = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan DrinkTime = TimeSpan.FromSeconds(2);

    /// <summary>How near a creature's centre has to be to the puddle's to stand in it.</summary>
    private const float StepRange = 0.6f;

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFShatterSystem _shatter = default!;
    [Dependency] private CFSurfaceLiquidSystem _liquids = default!;
    [Dependency] private CFAlchemicalItemSystem _items = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFCombatBridgeSystem _bridge = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFBrewSystem _brews = default!;
    [Dependency] private CFSurfaceReactionSystem _surfaces = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private readonly HashSet<Entity<MobStateComponent>> _standing = new();

    [SubscribeLocalEvent]
    private void OnHit(Entity<CFSmashPotionComponent> potion, ref ThrowDoHitEvent args)
    {
        if (!_net.IsServer || args.Target == args.Component.Thrower || !TryComp(potion, out CFShatterComponent? shatter))
            return;

        var target = args.Target;
        var thrower = args.Component.Thrower;
        if (!HasComp<MobStateComponent>(target) || _mobState.IsDead(target))
        {
            _shatter.Shatter((potion, shatter), thrower);
            return;
        }

        // It all goes over them: the creature gets the potion, so the floor gets nothing worth having.
        shatter.Reagent = null;
        if (!_shatter.TryBreak((potion, shatter), Transform(target).Coordinates, out _))
            return;

        if (TryComp(potion, out CFHealConsumableComponent? heal))
        {
            var amount = Heal(target, heal.HealDice, heal.HealDie, heal.HealBonus, thrower);
            _popup.PopupEntity(Loc.GetString("cf-alchemy-smash-heal", ("amount", amount)), target);
        }

        _items.RunDrinkEffects(potion, thrower ?? target, target);
    }

    /// <summary>Broken on the floor or an object: a healing potion's puddle still heals.</summary>
    [SubscribeLocalEvent]
    private void OnShattered(Entity<CFSmashPotionComponent> potion, ref CFShatteredEvent args)
    {
        if (args.Puddle is not { } puddle || !TryComp(potion, out CFHealConsumableComponent? heal))
            return;

        // A second potion on the same puddle does not add up: the stronger one counts.
        var now = _timing.CurTime;
        if (TryComp(puddle, out CFHealingPuddleComponent? old) && Average(old) >= Average(heal.HealDice, heal.HealDie, heal.HealBonus))
        {
            old.Expires = now + PuddleLasts;
            return;
        }

        var healing = EnsureComp<CFHealingPuddleComponent>(puddle);
        healing.Reagent = HealingDraught;
        healing.HealDice = heal.HealDice;
        healing.HealDie = heal.HealDie;
        healing.HealBonus = heal.HealBonus;
        healing.Expires = now + PuddleLasts;
        healing.NextCheck = now + CheckEvery;
    }

    private static float Average(CFHealingPuddleComponent puddle)
    {
        return Average(puddle.HealDice, puddle.HealDie, puddle.HealBonus);
    }

    private static float Average(int dice, int die, int bonus)
    {
        return dice * (die + 1) / 2f + bonus;
    }

    private int Heal(EntityUid target, int dice, int die, int bonus, EntityUid? healer)
    {
        _bridge.TryEnsureCombatTarget(target, out _, out _, out _);
        var amount = bonus;
        for (var i = 0; i < dice; i++)
        {
            amount += _random.Next(1, die + 1);
        }

        amount = Math.Max(0, amount);
        _dying.RestoreHitPoints(target, amount, healer);
        _vfx.Healing(target);
        return amount;
    }

    private void Use(Entity<CFHealingPuddleComponent> puddle, EntityUid target, string message)
    {
        var amount = Heal(target, puddle.Comp.HealDice, puddle.Comp.HealDie, puddle.Comp.HealBonus, target);
        _popup.PopupEntity(Loc.GetString(message, ("amount", amount)), target);

        // Only the potion goes, a bottle's worth. Blood or water it was spilled into stays.
        _liquids.Drain(puddle, puddle.Comp.Reagent, CFBrewSystem.Dose);
        if (!TryFindHealingBrew(puddle, puddle.Comp))
            RemCompDeferred<CFHealingPuddleComponent>(puddle);
    }

    /// <summary>A brew mixed or poured on the floor heals like a spilled potion once a bottle's worth lies there.</summary>
    [SubscribeLocalEvent]
    private void OnPuddleChanged(Entity<CFSurfaceComponent> puddle, ref SolutionChangedEvent args)
    {
        if (!_net.IsServer || TerminatingOrDeleted(puddle))
            return;

        // A puddle has one listener for this, so what else the change means goes from here.
        _surfaces.NotePuddle(puddle);
        if (HasComp<CFHealingPuddleComponent>(puddle))
            return;

        var healing = new CFHealingPuddleComponent();
        if (TryFindHealingBrew(puddle, healing))
            AddComp(puddle, healing);
    }

    /// <summary>Sets the healing from the strongest healing brew with a full dose in the puddle, if there is one.</summary>
    private bool TryFindHealingBrew(EntityUid uid, CFHealingPuddleComponent healing)
    {
        if (TerminatingOrDeleted(uid)
            || !TryComp(uid, out PuddleComponent? puddle)
            || !_solutions.TryGetSolution(uid, puddle.SolutionName, out _, out var solution))
        {
            return false;
        }

        CFHealConsumableComponent? best = null;
        foreach (var (reagent, _) in solution.Contents)
        {
            if (!_brews.TryGetHealing(reagent.Prototype, out var heal)
                || solution.GetTotalPrototypeQuantity(reagent.Prototype) < CFBrewSystem.Dose
                || best != null && Average(best.HealDice, best.HealDie, best.HealBonus) >= Average(heal.HealDice, heal.HealDie, heal.HealBonus))
            {
                continue;
            }

            best = heal;
            healing.Reagent = reagent.Prototype;
        }

        if (best == null)
            return false;

        healing.HealDice = best.HealDice;
        healing.HealDie = best.HealDie;
        healing.HealBonus = best.HealBonus;
        healing.Expires = TimeSpan.MaxValue;
        healing.NextCheck = _timing.CurTime + CheckEvery;
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFHealingPuddleComponent>();
        while (query.MoveNext(out var uid, out var puddle))
        {
            if (now < puddle.NextCheck)
                continue;

            puddle.NextCheck = now + CheckEvery;
            if (now >= puddle.Expires)
            {
                RemCompDeferred<CFHealingPuddleComponent>(uid);
                continue;
            }

            // Mopped up or washed out of a puddle that is still there.
            var least = puddle.Reagent == HealingDraught ? FixedPoint2.Epsilon : CFBrewSystem.Dose;
            if (_liquids.Amount(uid, puddle.Reagent) < least)
            {
                RemCompDeferred<CFHealingPuddleComponent>(uid);
                continue;
            }

            _standing.Clear();
            _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), StepRange, _standing);
            foreach (var (creature, _) in _standing)
            {
                if (!CanBeHealed(creature))
                    continue;

                Use((uid, puddle), creature, "cf-alchemy-puddle-roll");
                break;
            }
        }
    }

    /// <summary>Alive and hurt, so nobody wastes the puddle by walking through it at full health.</summary>
    private bool CanBeHealed(EntityUid creature)
    {
        if (!HasComp<MobStateComponent>(creature) || _mobState.IsDead(creature))
            return false;

        return !TryComp(creature, out CFCombatantComponent? combat) || combat.CurrentHp < combat.MaxHp;
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFHealingPuddleComponent> puddle, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<MobStateComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("cf-alchemy-puddle-drink-verb"),
            Priority = 2,
            Act = () =>
            {
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, DrinkTime, new CFDrinkPuddleDoAfterEvent(), puddle, target: puddle)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    CancelDuplicate = true,
                });
            },
        });
    }

    [SubscribeLocalEvent]
    private void OnDrink(Entity<CFHealingPuddleComponent> puddle, ref CFDrinkPuddleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_net.IsServer || TerminatingOrDeleted(puddle))
            return;

        args.Handled = true;
        Use(puddle, args.User, "cf-alchemy-puddle-drink");
    }
}
