using Content.Server.CF.GOAP.Combat;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.CombatMode;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>
/// Fights in turns. It keeps beside its target while its pool refills, and once the pool is full plans the turn as a
/// whole (<see cref="CFGOAPTurnPlanner"/>) and spends it in one burst, each part as soon as the last is done. A part
/// that cannot be done drops the rest, and it waits for the next full pool. With its target gone the step is over.
/// </summary>
public sealed partial class CFGOAPTurnStepSystem : CFGOAPStepSystem
{
    /// <summary>How long a Strike has to land before the burst is given up.</summary>
    private static readonly TimeSpan PartTimeout = TimeSpan.FromSeconds(3);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFGOAPTacticsSystem _tactics = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private CFMonsterAttackSystem _attacks = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Turn;

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        EnsureComp<CFGOAPTurnComponent>(ent).Parts.Clear();
        if (ent.Comp.Target is not { } target)
            return;

        _combatMode.SetInCombatMode(ent, true);
        Steering.Engage(ent, target);
    }

    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (ent.Comp.Target is not { } target || TerminatingOrDeleted(target))
            return true;

        var turn = EnsureComp<CFGOAPTurnComponent>(ent);
        if (turn.Index >= turn.Parts.Count)
        {
            Drop(ent, turn);
            if (_actions.ReadyCount(ent) < FullPool(ent) || !_tactics.PlanTurn(ent, turn.Parts, out _))
                return false;

            turn.Index = 0;
            turn.PartStarted = false;
        }

        RunPart(ent, turn, target);
        return false;
    }

    public override void End(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        RemComp<CFGOAPMeleeComponent>(ent);
        RemComp<CFGOAPTurnComponent>(ent);
    }

    private void RunPart(Entity<CFGOAPComponent> ent, CFGOAPTurnComponent turn, EntityUid target)
    {
        var part = turn.Parts[turn.Index];
        var now = _timing.CurTime;
        if (!turn.PartStarted)
        {
            turn.PartStarted = true;
            turn.PartSince = now;
            turn.Paid = false;
            if (part == CFGOAPTurnPart.Strike)
            {
                _attacks.PickFor(ent.Owner, target);
                EnsureComp<CFGOAPMeleeComponent>(ent).Target = target;

                // The weapon's own rate would space a burst out to one swing a second, as any monster fights. The
                // actions are what limit it: a burst spends them as fast as it has them.
                if (turn.Index > 0 && _melee.TryGetWeapon(ent, out var weaponUid, out var weapon) && weapon.NextAttack > now)
                {
                    weapon.NextAttack = now;
                    DirtyField(weaponUid, weapon, nameof(MeleeWeaponComponent.NextAttack));
                }
            }
        }

        // The turn was thought through before the first part, so the rest come back to back.
        if (turn.Index > 0)
            _actions.SkipThinking(ent);

        switch (part)
        {
            case CFGOAPTurnPart.Strike:
                if (turn.Paid)
                    Next(ent, turn);
                else if (now - turn.PartSince > PartTimeout)
                    Drop(ent, turn);
                break;

            case CFGOAPTurnPart.Demoralize:
            case CFGOAPTurnPart.Feint:
                if (_actions.StillThinking(ent))
                    return;

                _actions.FinishThinking(ent);
                var basic = part == CFGOAPTurnPart.Feint ? CFBasicAction.Feint : CFBasicAction.Demoralize;
                if (_maneuvers.TryUse(ent, basic, target))
                    Next(ent, turn);
                else
                    Drop(ent, turn);
                break;

            case CFGOAPTurnPart.RaiseShield:
                if (_shields.TryGetUsableShield(ent, out var shield) && !shield.Comp.Raised)
                    _interaction.UseInHandInteraction(ent, shield);

                Next(ent, turn);
                break;
        }
    }

    /// <summary>
    /// A Strike part is done once it has swung. An action spent on anything else meanwhile (standing up, Escape, the
    /// Grab after a monster's hit) is not the Strike.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnSwing(Entity<CFGOAPTurnComponent> ent, ref MeleeAttackEvent args)
    {
        var turn = ent.Comp;
        if (!turn.PartStarted || turn.Index >= turn.Parts.Count || turn.Parts[turn.Index] != CFGOAPTurnPart.Strike)
            return;

        turn.Paid = true;

        // Off at once, so the melee loop cannot swing a second time before the next part begins.
        StopSwinging(ent);
    }

    private void StopSwinging(EntityUid uid)
    {
        if (HasComp<CFGOAPMeleeComponent>(uid))
            RemCompDeferred<CFGOAPMeleeComponent>(uid);
    }

    private void Next(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        turn.Index++;
        turn.PartStarted = false;
    }

    /// <summary>The rest of the burst is dropped; the next is planned once the pool is full again.</summary>
    private void Drop(EntityUid uid, CFGOAPTurnComponent turn)
    {
        StopSwinging(uid);
        turn.Parts.Clear();
        turn.Index = 0;
        turn.PartStarted = false;
    }

    private int FullPool(EntityUid uid)
    {
        if (!TryComp(uid, out CFActionPoolComponent? pool))
            return 0;

        return pool.StaminaPerAction <= 0f
            ? pool.MaxActions
            : (int) MathF.Floor(CFActionPoolSystem.MaxStamina(pool) / pool.StaminaPerAction + 0.001f);
    }
}
