using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

public enum CFHydraAttack : byte
{
    Bite,
    Focused,
    Storm,
}

/// <summary>Intact heads and open stumps. A cauterized stump can never sprout again.</summary>
[RegisterComponent]
public sealed partial class CFHydraComponent : Component
{
    public int Heads = 5;
    public int Stumps;
    public int StrikesLeft = 5;
    public int HeadDamage;
    public EntityUid? HeadAttacker;
    public TimeSpan RecoverAt;
    public CFHydraAttack Attack;
    public EntityUid? SeveredBy;
    public TimeSpan SeveredAt;
}

/// <summary>Aiming changes only the next damaging single-target hit against this hydra.</summary>
[RegisterComponent]
public sealed partial class CFHydraAimComponent : Component
{
    public EntityUid Target;
    public bool Stump;
}

[RegisterComponent]
public sealed partial class CFHydraHeadHitsComponent : Component
{
    public readonly HashSet<EntityUid> Targets = new();
}

public sealed partial class CFHydraSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFHydraComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!_net.IsServer || !args.CanInteract || _mobs.IsDead(ent))
            return;

        var user = args.User;
        if (user == ent.Owner)
            return;

        if (!_factions.CanHarm(user, ent))
            return;

        if (ent.Comp.Heads > 0)
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-hydra-head", ("heads", ent.Comp.Heads)),
                Act = () => Aim(user, ent, false),
            });
        if (ent.Comp.Stumps > 0)
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-hydra-stump", ("stumps", ent.Comp.Stumps)),
                Act = () => Aim(user, ent, true),
            });
        if (CompOrNull<CFHydraAimComponent>(user)?.Target == ent.Owner)
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("cf-hydra-body"),
                Act = () => RemComp<CFHydraAimComponent>(user),
            });
    }

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFHydraComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterHydraBite"));
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterHydraFocused"));
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterHydraStorm"));
    }

    private static CFHydraAttack? AttackOf(CFMonsterButton button) => button switch
    {
        CFMonsterButton.HydraBite => CFHydraAttack.Bite,
        CFMonsterButton.HydraFocused => CFHydraAttack.Focused,
        CFMonsterButton.HydraStorm => CFHydraAttack.Storm,
        _ => null,
    };

    [SubscribeLocalEvent]
    private void OnButtonState(Entity<CFHydraComponent> ent, ref CFMonsterButtonStateEvent args)
    {
        if (AttackOf(args.Button) is { } attack)
            args.Toggled = ent.Comp.Attack == attack;
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFHydraComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (AttackOf(args.Button) is not { } attack)
            return;

        ent.Comp.Attack = attack;
        args.Done = true;
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<CFHydraComponent> ent, ref ExaminedEvent args)
    {
        if (_net.IsServer)
            args.PushMarkup(Loc.GetString("cf-hydra-status", ("heads", ent.Comp.Heads), ("stumps", ent.Comp.Stumps)));
    }

    public void Aim(EntityUid user, EntityUid target, bool stump)
    {
        var aim = EnsureComp<CFHydraAimComponent>(user);
        aim.Target = target;
        aim.Stump = stump;
    }

    [SubscribeLocalEvent]
    private void OnTurn(Entity<CFHydraComponent> ent, ref CFTurnRefilledEvent args)
    {
        ent.Comp.StrikesLeft = ent.Comp.Heads;
        ent.Comp.HeadDamage = 0;
    }

    // Turns refill independently in real time. Only this head's attacker or the hydra
    // can end the damage window. An unrelated creature refilling elsewhere must not heal it.
    [SubscribeLocalEvent]
    private void OnCreatureTurn(Entity<CFHydraHeadHitsComponent> ent, ref CFTurnRefilledEvent args)
    {
        if (!_net.IsServer)
            return;
        foreach (var target in ent.Comp.Targets)
        {
            if (TryComp(target, out CFHydraComponent? hydra) && hydra.HeadAttacker == ent.Owner)
                hydra.HeadDamage = 0;
        }
        ent.Comp.Targets.Clear();
    }

    /// <summary>True when the hit went to the head or stump instead of the body.</summary>
    public bool RouteDamage(EntityUid user, EntityUid target, int amount, string type, bool area = false)
    {
        if (amount <= 0 || !TryComp(target, out CFHydraComponent? hydra) || _mobs.IsDead(target))
            return false;

        var burns = CFDamageTypes.Same(_prototypes, type, "Fire") || CFDamageTypes.Same(_prototypes, type, "Acid");
        if (area)
        {
            if (burns && hydra.Stumps > 0)
                return Cauterize(target, hydra, hydra.Stumps, user);
            return false;
        }

        // An elemental rider on the same Strike that severed a head burns that stump immediately.
        if (burns && hydra.Stumps > 0 && hydra.SeveredBy == user && hydra.SeveredAt == _timing.CurTime
            && CompOrNull<CFHydraAimComponent>(user)?.Target != target)
        {
            hydra.SeveredBy = null;
            Cauterize(target, hydra, 1, user);
            return true;
        }

        if (!TryComp(user, out CFHydraAimComponent? aim) || aim.Target != target)
            return false;

        var stump = aim.Stump;
        RemComp<CFHydraAimComponent>(user);
        if (stump)
        {
            if (burns && hydra.Stumps > 0)
                Cauterize(target, hydra, 1, user);
            return true;
        }
        if (hydra.Heads == 0)
            return false;

        if (hydra.HeadAttacker != user || _timing.CurTime >= hydra.RecoverAt)
            hydra.HeadDamage = 0;

        hydra.HeadAttacker = user;
        EnsureComp<CFHydraHeadHitsComponent>(user).Targets.Add(target);
        hydra.RecoverAt = _timing.CurTime + TimeSpan.FromSeconds(6);
        hydra.HeadDamage += amount + (CFDamageTypes.Same(_prototypes, type, "Slashing") ? 5 : 0);
        if (hydra.HeadDamage < 15)
            return true;

        hydra.HeadDamage = 0;
        hydra.Heads--;
        hydra.Stumps++;
        hydra.StrikesLeft = Math.Max(0, hydra.StrikesLeft - 1);
        hydra.SeveredBy = burns ? null : user;
        hydra.SeveredAt = _timing.CurTime;
        _popup.PopupEntity(Loc.GetString("cf-hydra-severed", ("heads", hydra.Heads)), target);
        if (burns)
            Cauterize(target, hydra, 1, user);
        return true;
    }

    private bool Cauterize(EntityUid uid, CFHydraComponent hydra, int count, EntityUid user)
    {
        hydra.Stumps -= count;
        _popup.PopupEntity(Loc.GetString("cf-hydra-sear", ("stumps", hydra.Stumps)), uid);
        if (hydra.Heads + hydra.Stumps > 0)
            return false;

        _dying.Kill(uid, user);
        return true;
    }

    public void Regenerate(EntityUid uid, CFHydraComponent hydra)
    {
        if (hydra.Heads > 0)
            _effects.Heal(uid, uid, 3 * hydra.Heads);
        if (hydra.Stumps == 0 || hydra.Heads >= 10)
            return;

        var degree = _conditions.RollDefense(uid, CFDefenseType.Fortitude, 25, out _);
        if (Regrow(hydra, degree))
            _popup.PopupEntity(Loc.GetString("cf-hydra-regrow", ("heads", hydra.Heads)), uid);
    }

    public static bool Regrow(CFHydraComponent hydra, CFDegree degree)
    {
        var attempts = degree == CFDegree.CriticalSuccess ? 2 : degree == CFDegree.Success ? 1 : 0;
        if (attempts == 0 || hydra.Stumps == 0 || hydra.Heads >= 10)
            return false;

        while (attempts-- > 0 && hydra.Stumps > 0 && hydra.Heads < 10)
        {
            hydra.Stumps--;
            hydra.Heads = Math.Min(10, hydra.Heads + 2);
        }
        return true;
    }

    /// <summary>Stock has paid for one swing. Spend one more action for a two-action attack.</summary>
    public bool TryAssault(EntityUid user, CFHydraComponent hydra, IReadOnlySet<EntityUid> hits, CFStrikeWeaponStats fangs)
    {
        if (hydra.Heads == 0)
            return true;

        var npc = !HasComp<ActorComponent>(user);
        if (hydra.Heads == 1 || !npc && hydra.Attack == CFHydraAttack.Bite || !_actions.CanAffordActions(user, 1))
            return false;

        var targets = new List<EntityUid>();
        bool Legal(EntityUid uid)
        {
            return uid != user && HasComp<CFCombatantComponent>(uid) && _mobs.IsAlive(uid)
                && _factions.CanHarm(user, uid) && _sizes.InReach(user, uid)
                && _stealth.Detection(uid, user) == CFDetection.Observed
                && _interaction.InRangeUnobstructed(user, uid, 4f);
        }

        foreach (var target in hits)
        {
            if (!Legal(target))
                continue;
            targets.Add(target);
            break;
        }
        if (targets.Count == 0)
            return false;

        if (npc || hydra.Attack == CFHydraAttack.Storm)
        {
            foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(Transform(user).Coordinates, 4f))
            {
                if (targets.Count == hydra.Heads)
                    break;
                if (!targets.Contains(uid) && Legal(uid))
                    targets.Add(uid);
            }
        }

        if (!_actions.TrySpendActions(user, 1))
            return false;

        var map = _actions.MapPenalty(user, agile: false);
        if (npc ? targets.Count > 1 : hydra.Attack == CFHydraAttack.Storm)
        {
            foreach (var uid in targets)
                _strikes.PerformStrike(user, uid, fangs, user, melee: true, fixedMap: map);
        }
        else
        {
            var heads = hydra.Heads;
            _strikes.PerformStrike(user, targets[0], fangs, user, melee: true, extraDice: heads - 1,
                resolved: (degree, _) =>
                {
                    if (degree == CFDegree.Failure)
                        _effects.DealDamage(user, targets[0], _effects.Roll(2, 6, 7), "Piercing", critical: false);
                });
            for (var i = 1; i < heads; i++)
                _actions.CountAttack(user);
        }

        return true;
    }
}
