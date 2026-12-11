using Content.Server.CF.Shop;
using Content.Server.CF.Upkeep;
using Content.Server.EUI;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Resurrection;
using Content.Shared.DoAfter;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Resurrection;

/// <summary>
/// The Resurrect ritual (Player Core p. 394) as the Resurrection Gem does it. Our changes from the rules: the gem is the
/// whole cost, one creature rolls once with the best of Religion, Medicine and Society it is trained in, the DC is the
/// gem's flat 12, the ritual takes seconds, and the conditions of a plain success last until a long rest.
/// </summary>
public sealed partial class CFResurrectionSystem : EntitySystem
{
    /// <summary>The slot a gem has to be worn in to save its wearer.</summary>
    public const string WornSlot = "neck";

    private static readonly (string Skill, CFAbility Ability)[] Skills =
    {
        ("Religion", CFAbility.Wisdom),
        ("Medicine", CFAbility.Wisdom),
        ("Society", CFAbility.Intelligence),
    };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFCoinSystem _coins = default!;

    public override void Update(float frameTime)
    {
        // A ghost that never answers has refused.
        var query = EntityQueryEnumerator<CFResurrectionGemComponent>();
        while (query.MoveNext(out var uid, out var gem))
        {
            if (gem.PendingUser != null && _timing.CurTime >= gem.PendingUntil)
                Answer((uid, gem), false);
        }
    }

    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<CFResurrectionGemComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<CFCombatantComponent>(target))
            return;

        args.Handled = true;
        TryBegin(ent, args.User, target);
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<CFResurrectionGemComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanRaise(args.Target))
            return;

        var user = args.User;
        var target = args.Target;
        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("cf-resurrect-verb"),
            Act = () => TryBegin(ent, user, target),
        });
    }

    /// <summary>Only a dead player character can be raised.</summary>
    public bool CanRaise(EntityUid target)
    {
        return HasComp<CFPlayerCharacterComponent>(target)
               && HasComp<CFCombatantComponent>(target)
               && _mobState.IsDead(target);
    }

    /// <summary>
    /// The skill the creature rolls: the best modifier among Religion, Medicine and Society it is trained in. False
    /// when it is trained in none.
    /// </summary>
    public bool TryBestSkill(EntityUid user, out string skill, out int modifier)
    {
        skill = string.Empty;
        modifier = 0;
        if (!TryComp(user, out CFCombatantComponent? combat) || !TryComp(user, out CFAbilityScoreComponent? abilities))
            return false;

        foreach (var (id, ability) in Skills)
        {
            if (CFDefense.SkillRank(_prototypes, combat, id) < CFProficiencyRank.Trained)
                continue;

            var total = CFDefense.SkillModifier(_prototypes, combat, abilities, id, ability, _conditions.SkillBonus(user, id));
            if (skill.Length > 0 && total <= modifier)
                continue;

            skill = id;
            modifier = total;
        }

        return skill.Length > 0;
    }

    /// <summary>Begins the ritual over a body. False, with the reason shown to the user, when it cannot begin.</summary>
    public bool TryBegin(Entity<CFResurrectionGemComponent> gem, EntityUid user, EntityUid target)
    {
        if (!CanRaise(target))
        {
            _popup.PopupEntity(Loc.GetString("cf-resurrect-not-dead"), user, user);
            return false;
        }

        if (!TryBestSkill(user, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("cf-resurrect-untrained"), user, user);
            return false;
        }

        if (gem.Comp.PendingUser != null)
            return false;

        _popup.PopupEntity(Loc.GetString("cf-resurrect-begin", ("target", target)), target, PopupType.Medium);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, gem.Comp.RitualSeconds, new CFResurrectDoAfterEvent(), eventTarget: gem.Owner, target: target, used: gem.Owner)
        {
            BreakOnMove = true,
            NeedHand = true,
            BreakOnDropItem = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnDoAfter(Entity<CFResurrectionGemComponent> ent, ref CFResurrectDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!CanRaise(target))
            return;

        // The soul must wish to return. A player still in the body does. A ghost is asked. Anyone else is gone.
        if (!TryFindSoul(target, out _, out var session))
        {
            _popup.PopupEntity(Loc.GetString("cf-resurrect-no-soul"), args.User, args.User, PopupType.Medium);
            return;
        }

        if (session.AttachedEntity == target)
        {
            Finish(ent, args.User, target);
            return;
        }

        ent.Comp.PendingUser = args.User;
        ent.Comp.PendingTarget = target;
        ent.Comp.PendingUntil = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.AnswerSeconds);
        _popup.PopupEntity(Loc.GetString("cf-resurrect-calling"), args.User, args.User, PopupType.Medium);
        _eui.OpenEui(new CFResurrectEui(this, ent), session);
    }

    /// <summary>The ghost's answer, or no answer in time.</summary>
    public void Answer(Entity<CFResurrectionGemComponent> gem, bool accepted)
    {
        if (gem.Comp.PendingUser is not { } user || gem.Comp.PendingTarget is not { } target)
            return;

        gem.Comp.PendingUser = null;
        gem.Comp.PendingTarget = null;
        if (TerminatingOrDeleted(user) || TerminatingOrDeleted(target) || TerminatingOrDeleted(gem.Owner))
            return;

        if (!accepted)
        {
            _popup.PopupEntity(Loc.GetString("cf-resurrect-refused"), user, user, PopupType.Medium);
            return;
        }

        // The gem has to be where it was: in the hand of someone still standing over the body.
        if (!_hands.IsHolding(user, gem.Owner) || !_mobState.IsAlive(user) || !CanRaise(target))
        {
            _popup.PopupEntity(Loc.GetString("cf-resurrect-broken"), user, user, PopupType.Medium);
            return;
        }

        Finish(gem, user, target);
    }

    private void Finish(Entity<CFResurrectionGemComponent> gem, EntityUid user, EntityUid target)
    {
        Apply(gem, user, target, Roll(gem.Comp));
    }

    private int Roll(CFResurrectionGemComponent gem)
    {
        if (gem.NextRoll <= 0)
            return _random.Next(1, 21);

        var fixedRoll = gem.NextRoll;
        gem.NextRoll = 0;
        return fixedRoll;
    }

    /// <summary>
    /// The roll and what comes of it: a critical success raises the target with full Hit Points, a success with 1 and
    /// the sickness, a failure does nothing, and a critical failure shatters the gem. The gem is spent on a success.
    /// </summary>
    public CFDegree Apply(Entity<CFResurrectionGemComponent> gem, EntityUid roller, EntityUid target, int d20)
    {
        if (!TryBestSkill(roller, out var skill, out var modifier))
            return CFDegree.Failure;

        var degree = CFDegrees.DegreeOfSuccess(d20, modifier, gem.Comp.Dc);
        _popup.PopupEntity(
            Loc.GetString("cf-resurrect-roll",
                ("skill", skill),
                ("total", d20 + modifier),
                ("dc", gem.Comp.Dc),
                ("result", Loc.GetString($"cf-resurrect-{degree.ToString().ToLowerInvariant()}"))),
            target,
            PopupType.Large);

        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                Raise(target, roller, fullHp: true);
                QueueDel(gem.Owner);
                break;
            case CFDegree.Success:
                Raise(target, roller, fullHp: false);
                QueueDel(gem.Owner);
                break;
            case CFDegree.CriticalFailure:
                QueueDel(gem.Owner);
                break;
        }

        return degree;
    }

    private void Raise(EntityUid target, EntityUid roller, bool fullHp)
    {
        // A creature saved at the point of death may not be at 0 yet (an effect that kills outright).
        if (!_mobState.IsDead(target) && TryComp(target, out CFCombatantComponent? combat) && combat.CurrentHp > 0)
        {
            combat.CurrentHp = 0;
            Dirty(target, combat);
        }

        _dying.Resurrect(target, fullHp, roller);
        if (!fullHp)
            ApplySickness(target, roller);

        _vfx.Healing(target);
        ReturnSoul(target);
    }

    private void ApplySickness(EntityUid target, EntityUid source)
    {
        EnsureComp<CFResurrectionSicknessComponent>(target);
        _conditions.ApplyCondition(target, CFConditionKind.Clumsy, 1, (float) TimeSpan.FromDays(1).TotalSeconds, source, 0);
        _conditions.SetMarker(target, CFConditionKind.Drained, 1);
        _conditions.SetMarker(target, CFConditionKind.Enfeebled, 1);
    }

    /// <summary>A long rest ends what a plain success left on the creature.</summary>
    public void EndSickness(EntityUid mob)
    {
        if (!RemComp<CFResurrectionSicknessComponent>(mob))
            return;

        // Clumsy has no way to be taken off, so it is set to run out at once.
        _conditions.ApplyCondition(mob, CFConditionKind.Clumsy, 1, 1f, mob, 0);
        _conditions.SetMarker(mob, CFConditionKind.Drained, 0);
        _conditions.SetMarker(mob, CFConditionKind.Enfeebled, 0);
    }

    /// <summary>
    /// The player whose character this body is, when they could come back to it: still in it, or a ghost. A player who
    /// has taken another body, or left the game, is gone.
    /// </summary>
    private bool TryFindSoul(EntityUid body, out EntityUid mindId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ICommonSession? session)
    {
        session = null;
        if (!_mind.TryGetMind(body, out mindId, out var mind))
        {
            // The mind may have left for good, as a ghost who cannot return. The body remembers its player.
            if (CompOrNull<CFPlayerBodyComponent>(body)?.User is not { } user
                || !_mind.TryGetMind(user, out var found, out mind)
                || found is not { } foundId)
            {
                return false;
            }

            mindId = foundId;
        }

        if (mind.UserId is not { } userId || !_player.TryGetSessionById(userId, out session))
            return false;

        return session.AttachedEntity == body || HasComp<GhostComponent>(session.AttachedEntity);
    }

    private void ReturnSoul(EntityUid body)
    {
        if (TryFindSoul(body, out var mindId, out var session) && session.AttachedEntity != body)
            _mind.TransferTo(mindId, body);
    }

    /// <summary>Worn on the neck, the gem rolls for its wearer the moment before death.</summary>
    [SubscribeLocalEvent]
    private void OnAboutToDie(Entity<CFCombatantComponent> ent, ref CFAboutToDieEvent args)
    {
        if (args.Cancelled
            || !_inventory.TryGetSlotEntity(ent.Owner, WornSlot, out var worn)
            || !TryComp(worn, out CFResurrectionGemComponent? gem)
            || !TryBestSkill(ent, out _, out _))
        {
            return;
        }

        var degree = Apply((worn.Value, gem), ent, ent, Roll(gem));
        args.Cancelled = degree is CFDegree.CriticalSuccess or CFDegree.Success;
    }

    [SubscribeLocalEvent]
    private void OnConjure(ref CFConjureItemRequestEvent args)
    {
        TryConjure(args.User, args.Prototype, args.Copper, args.MinLevel);
    }

    /// <summary>
    /// Makes an item for its price, in the user's free hand or at their feet. False, with nothing taken, when the user
    /// is of too low a level or cannot pay.
    /// </summary>
    public bool TryConjure(EntityUid user, EntProtoId prototype, int copper, int minLevel)
    {
        if (!TryComp(user, out CFCombatantComponent? combat) || combat.Level < minLevel)
        {
            _popup.PopupEntity(Loc.GetString("cf-conjure-level", ("level", minLevel)), user, user);
            return false;
        }

        if (!_coins.TrySpend(user, copper))
        {
            _popup.PopupEntity(Loc.GetString("cf-conjure-coins", ("price", Content.Shared.CF.Shop.CFCoins.FormatPrice(copper))), user, user);
            return false;
        }

        var item = SpawnAttachedTo(prototype, Transform(user).Coordinates);
        _hands.TryPickupAnyHand(user, item, animate: false);
        return true;
    }
}
