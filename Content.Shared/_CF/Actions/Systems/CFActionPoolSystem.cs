using Content.Shared.Actions.Events;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Actions;

/// <summary>
/// Spends action stamina on strikes, shots, and radial activities, then returns it a point at a time.
/// This is not <c>StaminaComponent</c>: that pool paralyzes a creature at the cap and is shared with stun weapons.
/// </summary>
public sealed partial class CFActionPoolSystem : EntitySystem
{
    /// <summary>An NPC that has not tried to attack for this long after it finished thinking starts over.</summary>
    private static readonly TimeSpan ThinkingLapse = TimeSpan.FromSeconds(0.5);

    [Dependency] private CFSpellshapeSystem _spellshapes = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private Content.Shared.CF.Cover.CFCoverSystem _cover = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private CFWaterSystem _water = default!;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFActionPoolComponent>();
        while (query.MoveNext(out var uid, out var pool))
        {
            var max = MaxStamina(pool);
            var regen = RegenSeconds(uid, pool);
            if (pool.Stamina >= max || regen <= 0f)
            {
                pool.RegenProgress = 0f;
                // A full pool is a new turn, and what is left of MAP clears. A partial refill only takes a stage off.
                if (pool.Stamina >= max && (pool.MapAttacks != 0 || pool.Flourished))
                {
                    pool.MapAttacks = 0;
                    pool.Flourished = false;
                    Dirty(uid, pool);
                    RaiseLocalEvent(uid, new CFTurnRefilledEvent());
                }

                continue;
            }

            pool.RegenProgress += frameTime;
            if (pool.RegenProgress < regen)
                continue;

            var gained = (int) (pool.RegenProgress / regen);
            pool.RegenProgress -= gained * regen;
            var before = pool.Stamina;
            pool.Stamina = Math.Min(max, pool.Stamina + gained);

            // Each action regained takes one stage off MAP. The count is capped first,
            // so three attacks and one action back is -5, not -10.
            var actionsBack = ActionsRegained(pool, before, pool.Stamina);
            if (actionsBack > 0 && pool.MapAttacks > 0)
                pool.MapAttacks = Math.Max(0, Math.Min(pool.MapAttacks, CFMelee.MaxMapStage) - actionsBack);

            var refilled = pool.Stamina >= max;
            if (refilled)
            {
                pool.MapAttacks = 0;
                pool.Flourished = false;
            }

            Dirty(uid, pool);
            if (refilled)
                RaiseLocalEvent(uid, new CFTurnRefilledEvent());
        }
    }

    /// <summary>How many whole actions became ready going from <paramref name="before"/> to <paramref name="after"/> stamina.</summary>
    private static int ActionsRegained(CFActionPoolComponent pool, float before, float after)
    {
        if (pool.StaminaPerAction <= 0f)
            return 0;

        var was = (int) MathF.Floor(Math.Max(0f, before) / pool.StaminaPerAction + 0.001f);
        var now = (int) MathF.Floor(Math.Max(0f, after) / pool.StaminaPerAction + 0.001f);
        return Math.Max(0, now - was);
    }

    /// <summary>Seconds this creature takes to regain a point: players and NPCs recover at different speeds.</summary>
    public float RegenSeconds(EntityUid uid, CFActionPoolComponent pool)
    {
        return HasComp<ActorComponent>(uid) ? pool.RegenSeconds : pool.NpcRegenSeconds;
    }

    /// <summary>
    /// Gives the creature a pool if it has none. A negative stamina value starts full.
    /// </summary>
    public void Ensure(EntityUid uid)
    {
        var pool = EnsureComp<CFActionPoolComponent>(uid);
        if (pool.Stamina >= 0f)
            return;

        pool.Stamina = MaxStamina(pool);
        Dirty(uid, pool);
    }

    /// <summary>
    /// Changes how many actions this creature can hold.
    /// Raising the cap grants the new stamina immediately, so haste's extra action is usable at once.
    /// Lowering the cap clamps what they currently hold.
    /// </summary>
    public void SetMaxActions(EntityUid uid, int max, CFActionPoolComponent? pool = null)
    {
        if (!Resolve(uid, ref pool))
            return;

        max = Math.Max(0, max);
        var oldMax = MaxStamina(pool);
        pool.MaxActions = max;
        var newMax = MaxStamina(pool);
        if (pool.Stamina < 0f)
            pool.Stamina = newMax;
        else if (newMax > oldMax)
            pool.Stamina += newMax - oldMax;

        pool.Stamina = Math.Clamp(pool.Stamina, 0f, newMax);
        Dirty(uid, pool);
    }

    public static float MaxStamina(CFActionPoolComponent pool)
    {
        return Math.Max(0, pool.MaxActions) * Math.Max(0f, pool.StaminaPerAction);
    }

    /// <summary>
    /// Penalty for the next attack roll. <paramref name="agile"/> uses −4/−8 instead of −5/−10.
    /// The first attack since the pool was full is +0, and each action regained takes one stage off.
    /// </summary>
    public int MapPenalty(EntityUid uid, bool agile, CFActionPoolComponent? pool = null)
    {
        if (!Resolve(uid, ref pool, false))
            return 0;

        return CFMelee.MapPenalty(pool.MapAttacks, agile);
    }

    /// <summary>Counts one attack roll. Misses count. Actions that do not roll an attack do not.</summary>
    public void CountAttack(EntityUid uid, CFActionPoolComponent? pool = null)
    {
        EndAttackCover(uid);
        CountRoll(uid, pool);
    }

    /// <summary>A shot or throw exposes the attacker on release. It may land after they duck again.</summary>
    public void EndAttackCover(EntityUid uid)
    {
        _shields.EndCover(uid);
        _cover.EndCover(uid);
    }

    /// <summary>Count a projectile's attack when it reaches a target, keeping cover taken since launch.</summary>
    public void CountImpact(EntityUid uid)
    {
        CountRoll(uid, null);
    }

    private void CountRoll(EntityUid uid, CFActionPoolComponent? pool)
    {
        if (_net.IsServer)
            _water.SpendBreath(uid, exertion: true);
        if (!_net.IsServer || !Resolve(uid, ref pool, false))
            return;

        pool.MapAttacks++;
        Dirty(uid, pool);
    }

    /// <summary>
    /// The penalty for a check with the attack trait that is not a Strike, counting it as an attack where
    /// <paramref name="map"/> says so. A matching agile weapon reduces the penalty for its maneuver.
    /// </summary>
    public int TakeAttackMap(EntityUid uid, CFAttackMap map, bool agile = false)
    {
        if (map == CFAttackMap.None || !TryComp(uid, out CFActionPoolComponent? pool))
            return 0;

        // The Strike just made has already counted, so its penalty is one stage back.
        var stage = map is CFAttackMap.WithStrike or CFAttackMap.AfterStrike
            ? Math.Max(0, pool.MapAttacks - 1)
            : pool.MapAttacks;
        var penalty = CFMelee.MapPenalty(stage, agile);
        if (map != CFAttackMap.AfterStrike)
            CountAttack(uid, pool);

        return penalty;
    }

    /// <summary>Drops one attack off the multiple-attack count. Exacting Strike uses this on a miss.</summary>
    public void UndoAttack(EntityUid uid, CFActionPoolComponent? pool = null)
    {
        if (!_net.IsServer || !Resolve(uid, ref pool, false) || pool.MapAttacks <= 0)
            return;

        pool.MapAttacks--;
        Dirty(uid, pool);
    }

    [SubscribeLocalEvent]
    private void OnFlourishAttempt(Entity<CFFlourishComponent> ent, ref ActionAttemptEvent args)
    {
        if (CanFlourish(args.User))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-act-flourish-used");
    }

    [SubscribeLocalEvent]
    private void OnFlourishPerformed(Entity<CFFlourishComponent> ent, ref ActionPerformedEvent args)
    {
        MarkFlourish(args.Performer, preserveFlurry: HasComp<CFFlurryManeuversComponent>(ent));
    }

    /// <summary>Whether a flourish is still available. A creature with no pool always can.</summary>
    public bool CanFlourish(EntityUid uid)
    {
        return !TryComp(uid, out CFActionPoolComponent? pool) || !pool.Flourished;
    }

    public void MarkFlourish(EntityUid uid, bool preserveFlurry = false)
    {
        if (!_net.IsServer || !TryComp(uid, out CFActionPoolComponent? pool))
            return;

        if (!preserveFlurry)
            EntityManager.System<CFManeuverSystem>().CancelFlurry(uid);
        pool.Flourished = true;
        Dirty(uid, pool);
    }

    public int ReadyCount(EntityUid uid, CFActionPoolComponent? pool = null)
    {
        if (!Resolve(uid, ref pool, false))
            return int.MaxValue;

        if (pool.StaminaPerAction <= 0f)
            return pool.MaxActions;

        return (int) MathF.Floor(Math.Max(0f, pool.Stamina) / pool.StaminaPerAction);
    }

    /// <summary>What <paramref name="action"/> costs <paramref name="user"/>: its own cost, and one more for a spell while a spellshape is on.</summary>
    public int ActionCount(EntityUid action, EntityUid user)
    {
        if (FreeCommandReady(user) && IsAnimalCommand(action))
            return 0;
        return ActionCount(action) + _spellshapes.Surcharge(user, action);
    }

    /// <summary>How many actions a radial activity costs. Free activities and reactions cost nothing.</summary>
    public int ActionCount(EntityUid action)
    {
        // A spellshape is a toggle. Its action is paid with each spell cast while it is on.
        if (HasComp<CFSpellshapeComponent>(action))
            return 0;

        // A volley costs one action per bolt, paid on the opening click.
        if (TryComp(action, out CFProjectileDeliveryComponent? bolts) && bolts.IsVolley)
            return bolts.PayThisShot ? bolts.ClampedBolts : 0;

        if (!TryComp(action, out CFRadialSlotComponent? slot))
            return 1;

        if (slot.Group is CFRadialGroup.Free or CFRadialGroup.Reaction)
            return 0;

        // A spell cast with 1, 2 or 3 actions picks how many from its mode menu (Heal, Harm).
        if (TryComp(action, out CFModeChoiceComponent? mode) && mode.ChosenOption() is { Actions: > 0 } chosen)
            return chosen.Actions;

        if (slot.Actions > 0)
            return slot.Actions;

        if (slot.Group == CFRadialGroup.Spell
            && TryComp(action, out CFSpellComponent? spell)
            && _prototypes.TryIndex(spell.Spell, out CFSpellPrototype? proto))
            return Count(proto.ActionCost);

        return slot.Group == CFRadialGroup.Spell ? 2 : 1;
    }

    /// <summary>
    /// The cost icon for an action's button: what it costs before any choice is made. An action whose modes or bolts
    /// cost different amounts is <see cref="CFCostIcon.Variable"/>. An action with no radial slot has none.
    /// </summary>
    /// <param name="user">Who would use it: a spell costs one more while this creature has a spellshape on.</param>
    public CFCostIcon CostIcon(EntityUid action, EntityUid? user)
    {
        var icon = CostIcon(action);
        if (user is not { } caster || _spellshapes.Surcharge(caster, action) <= 0)
            return icon;

        return icon switch
        {
            CFCostIcon.Free => CFCostIcon.One,
            CFCostIcon.One => CFCostIcon.Two,
            CFCostIcon.Two => CFCostIcon.Three,
            _ => icon,
        };
    }

    public CFCostIcon CostIcon(EntityUid action)
    {
        if (!TryComp(action, out CFRadialSlotComponent? slot))
            return CFCostIcon.None;

        if (slot.CostIcon != CFCostIcon.Auto)
            return slot.CostIcon;

        if (slot.Group == CFRadialGroup.Reaction)
            return CFCostIcon.Reaction;

        if (slot.Group == CFRadialGroup.Free)
            return CFCostIcon.Free;

        if (TryComp(action, out CFProjectileDeliveryComponent? bolts) && bolts.IsVolley)
            return CFCostIcon.Variable;

        var own = OwnCostIcon(action, slot);
        if (!TryComp(action, out CFModeChoiceComponent? choice))
            return own;

        // A mode that names no cost uses the action's own.
        var seen = CFCostIcon.Auto;
        foreach (var mode in choice.Modes)
        {
            var cost = mode.Actions > 0 ? FromCount(mode.Actions) : own;
            if (seen != CFCostIcon.Auto && cost != seen)
                return CFCostIcon.Variable;

            seen = cost;
        }

        return seen == CFCostIcon.Auto ? own : seen;
    }

    private CFCostIcon OwnCostIcon(EntityUid action, CFRadialSlotComponent slot)
    {
        if (slot.Actions > 0)
            return FromCount(slot.Actions);

        if (slot.Group != CFRadialGroup.Spell)
            return CFCostIcon.One;

        if (!TryComp(action, out CFSpellComponent? spell) || !_prototypes.TryIndex(spell.Spell, out CFSpellPrototype? proto))
            return CFCostIcon.Two;

        return proto.ActionCost switch
        {
            CFSpellActionCost.One => CFCostIcon.One,
            CFSpellActionCost.Three => CFCostIcon.Three,
            CFSpellActionCost.Free => CFCostIcon.Free,
            CFSpellActionCost.Reaction => CFCostIcon.Reaction,
            CFSpellActionCost.Variable => CFCostIcon.Variable,
            _ => CFCostIcon.Two,
        };
    }

    private static CFCostIcon FromCount(int actions)
    {
        return actions switch
        {
            <= 1 => CFCostIcon.One,
            2 => CFCostIcon.Two,
            _ => CFCostIcon.Three,
        };
    }

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFActionPoolComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Stamina >= 0f)
            return;

        ent.Comp.Stamina = MaxStamina(ent.Comp);
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnCombatantMapInit(Entity<CFCombatantComponent> ent, ref MapInitEvent args)
    {
        if (!HasComp<MobStateComponent>(ent) || HasComp<CFMaterialComponent>(ent))
            return;

        Ensure(ent);
    }

    [SubscribeLocalEvent]
    private void OnAttackAttempt(Entity<CFActionPoolComponent> ent, ref AttackAttemptEvent args)
    {
        // A check with no target and no weapon is not a swing. Flanking uses that form.
        if (args.Disarm || args.Target == null && args.Weapon == null)
            return;

        if (!CanAfford(ent.Comp, 1))
        {
            args.Cancel();
            PopupEmpty(ent.Owner, ent.Comp);
            return;
        }

        // Swings at doors and other obstacles need no thought. No target at all is an NPC's deliberate miss.
        if ((args.Target is not { } target || HasComp<MobStateComponent>(target)) && StillThinking(ent, ent.Comp))
            args.Cancel();
    }

    /// <summary>For an NPC's action against a creature that is not a swing or a shot, such as Demoralize.</summary>
    public bool StillThinking(EntityUid uid)
    {
        return TryComp(uid, out CFActionPoolComponent? pool) && StillThinking(uid, pool);
    }

    /// <summary>
    /// The NPC has already thought this turn through, so its next attack goes without the wait. Called while a burst of
    /// planned actions runs, so the parts after the first come back to back.
    /// </summary>
    public void SkipThinking(EntityUid uid)
    {
        if (TryComp(uid, out CFActionPoolComponent? pool))
            pool.ThinkingUntil = _timing.CurTime;
    }

    /// <summary>The NPC has acted, so its next attack starts a new wait.</summary>
    public void FinishThinking(EntityUid uid)
    {
        if (TryComp(uid, out CFActionPoolComponent? pool))
            pool.ThinkingUntil = TimeSpan.Zero;
    }

    /// <summary>
    /// The AI has already chosen to attack by the time it gets here, so this one check covers stock HTN and GOAP.
    /// The first attempt starts the timer, and the attack goes ahead once it has run out.
    /// </summary>
    private bool StillThinking(EntityUid uid, CFActionPoolComponent pool)
    {
        if (!_net.IsServer || HasComp<ActorComponent>(uid))
            return false;

        var seconds = CompOrNull<CFCombatantComponent>(uid)?.ThinkingTimer ?? 1f;
        if (seconds <= 0f)
            return false;

        var now = _timing.CurTime;
        if (pool.ThinkingUntil == TimeSpan.Zero || now > pool.ThinkingUntil + ThinkingLapse)
        {
            pool.ThinkingUntil = now + TimeSpan.FromSeconds(seconds);
            return true;
        }

        return now < pool.ThinkingUntil;
    }

    [SubscribeLocalEvent]
    private void OnMeleeAttack(Entity<CFActionPoolComponent> ent, ref MeleeAttackEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        ent.Comp.ThinkingUntil = TimeSpan.Zero;
        TrySpend(ent, ent.Comp, 1);
        _stealth.Reveal(ent);
    }

    [SubscribeLocalEvent]
    private void OnShotAttempt(Entity<CFActionPoolComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!CanAfford(ent.Comp, ShotCost(args.Used, ent)))
        {
            args.Cancel();
            PopupEmpty(ent.Owner, ent.Comp);
            return;
        }

        if (StillThinking(ent, ent.Comp))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnGunShot(Entity<GunComponent> weapon, ref GunShotEvent args)
    {
        if (!_timing.IsFirstTimePredicted || !TryComp(args.User, out CFActionPoolComponent? pool))
            return;

        pool.ThinkingUntil = TimeSpan.Zero;
        TrySpend(args.User, pool, ShotCost(weapon, args.User));

        if (HasComp<CFRangedWeaponComponent>(weapon))
            EndAttackCover(args.User);

        _stealth.RevealAfterShot(args.User);
    }

    /// <summary>Throwing a thrown weapon is a Strike, paid as it leaves the hand. Tossing anything else stays free.</summary>
    [SubscribeLocalEvent(after: [typeof(PacificationSystem)])]
    private void OnBeforeThrow(Entity<CFActionPoolComponent> ent, ref BeforeThrowEvent args)
    {
        // An exploding bead is activated and then hurled.
        if (!args.Cancelled && HasComp<Content.Shared.CF.Items.CFThrownBlastComponent>(args.ItemUid))
        {
            if (!TrySpendActions(ent, Content.Shared.CF.Items.CFThrownBlastComponent.Actions))
                args.Cancelled = true;
            return;
        }

        // These activities pay through the radial action once the throw succeeds.
        if (args.Cancelled || _weapons.ThrownIncrement(args.ItemUid) <= 0
            || CompOrNull<CFReboundingFlightComponent>(args.ItemUid)?.Thrower == ent.Owner
            || CompOrNull<CFWeaponComponent>(args.ItemUid)?.PendingLaunchFeet > 0)
            return;

        if (!TrySpendActions(ent, 1, stealthy: true))
        {
            args.Cancelled = true;
            return;
        }

        // As with a shot, a hidden thrower stays hidden until the Strike lands.
        _stealth.RevealAfterShot(ent);
    }

    /// <summary>
    /// A shot is one Strike action. The reload is paid when the weapon is loaded (<see cref="CFReloadSystem"/>), except
    /// by a monster whose <see cref="CFArrowSupplyComponent"/> nocks the next round at once: it pays the reload with the shot.
    /// </summary>
    private int ShotCost(EntityUid weapon, EntityUid user)
    {
        if (!HasComp<CFArrowSupplyComponent>(user) || !TryComp(weapon, out CFRangedWeaponComponent? ranged)
            || EntityManager.System<CFArrowSupplySystem>().RunningReload(user, weapon))
            return 1;

        return 1 + Math.Max(0, ranged.Reload);
    }

    [SubscribeLocalEvent]
    private void OnActionAttempt(Entity<CFRadialSlotComponent> ent, ref ActionAttemptEvent args)
    {
        if (HasComp<CFMoonRampageComponent>(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-moon-rampage");
            return;
        }

        if (HasComp<CFPollenDrawComponent>(args.User))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-pollen-drawn");
            return;
        }

        if (CompOrNull<CFLeshyComponent>(args.User)?.Rooted == true && !HasComp<CFLeshyShapeActionComponent>(ent))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-leshy-rooted");
            return;
        }

        if (CompOrNull<CFSensesComponent>(args.User)?.DefiesDarkness == true
            && EntityManager.System<CFEffectSystem>().SourceTraits(ent.Owner).Contains("Darkness"))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("cf-defy-darkness-restricted");
            return;
        }

        if (!TryComp(args.User, out CFActionPoolComponent? pool))
            return;

        var count = ActionCount(ent, args.User);
        if (count <= 0 || CanAfford(pool, count))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-action-not-enough");
    }

    [SubscribeLocalEvent]
    private void OnActionPerformed(Entity<CFRadialSlotComponent> ent, ref ActionPerformedEvent args)
    {
        if (!_timing.IsFirstTimePredicted || !TryComp(args.Performer, out CFActionPoolComponent? pool))
            return;

        TrySpend(args.Performer, pool, ActionCount(ent, args.Performer));
        AfterZoophonicAction(args.Performer, ent);
        // The radial action pays for this throw, bypassing OnBeforeThrow's delayed reveal.
        if (HasComp<CFReboundingTossComponent>(ent) || HasComp<CFGallopingLaunchComponent>(ent))
            _stealth.RevealAfterShot(args.Performer);
        else
            _stealth.Reveal(args.Performer);
    }

    /// <summary>
    /// Spends <paramref name="actions"/> for an activity that is not an action on the wheel (disabling a trap).
    /// A creature without an action pool always can. Shows the usual popup when it cannot afford it.
    /// With <paramref name="stealthy"/>, the caller handles revelation after Hide, Sneak or a Strike.
    /// </summary>
    public bool TrySpendActions(EntityUid uid, int actions, bool stealthy = false)
    {
        if (!TryComp(uid, out CFActionPoolComponent? pool))
            return true;

        if (!CanAfford(pool, actions))
        {
            PopupEmpty(uid, pool);
            return false;
        }

        TrySpend(uid, pool, actions);
        if (!stealthy)
            _stealth.Reveal(uid);

        return true;
    }

    /// <summary>Whether the creature could pay now, without spending anything.</summary>
    public bool CanAffordActions(EntityUid uid, int actions)
    {
        return !TryComp(uid, out CFActionPoolComponent? pool) || CanAfford(pool, actions);
    }

    private bool CanAfford(CFActionPoolComponent pool, int actions)
    {
        if (actions <= 0)
            return true;

        var cost = pool.StaminaPerAction * actions;
        return cost <= 0f || pool.Stamina + 0.001f >= cost;
    }

    private void TrySpend(EntityUid uid, CFActionPoolComponent pool, int actions)
    {
        if (actions <= 0 || pool.StaminaPerAction <= 0f)
            return;

        var cost = pool.StaminaPerAction * actions;
        if (pool.Stamina + 0.001f < cost)
            return;

        pool.Stamina = Math.Max(0f, pool.Stamina - cost);
        Dirty(uid, pool);

        if (FreeCommandReady(uid))
            SetCommandReady(uid, false);
        var spent = new CFActionsSpentEvent(actions);
        RaiseLocalEvent(uid, ref spent);
    }

    private void PopupEmpty(EntityUid uid, CFActionPoolComponent pool)
    {
        if (_timing.CurTime < pool.NextEmptyPopup)
            return;

        pool.NextEmptyPopup = _timing.CurTime + TimeSpan.FromSeconds(1.5);
        _popup.PopupEntity(Loc.GetString("cf-action-not-enough"), uid, uid);
    }

    private static int Count(CFSpellActionCost cost)
    {
        return cost switch
        {
            CFSpellActionCost.One => 1,
            CFSpellActionCost.Three => 3,
            CFSpellActionCost.Free => 0,
            CFSpellActionCost.Reaction => 0,
            _ => 2,
        };
    }
}
