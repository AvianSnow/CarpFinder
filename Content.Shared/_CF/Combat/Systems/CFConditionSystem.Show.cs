using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFEnjoyShowComponent : Component;

/// <summary>Remember each performer separately, using the strongest circumstance modifier of each sign.</summary>
[RegisterComponent]
public sealed partial class CFShowAudienceComponent : Component
{
    public Dictionary<EntityUid, (int Modifier, TimeSpan Until)> Performers = new();
}

public sealed partial class CFConditionSystem
{
    [SubscribeLocalEvent]
    private void OnEnjoyShow(Entity<CFEnjoyShowComponent> action, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (_net.IsClient)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (user == target || !TryComp(user, out CFCombatantComponent? combat)
            || !EntityManager.System<CFEffectSystem>().CanTarget(action, user, target)
            || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, target, 6.25f)
            || !EntityManager.System<ActionBlockerSystem>().CanSpeak(user) || Deafened(target)
            || IsImmuneToTraits(target, CompOrNull<CFTraitComponent>(action)?.Traits))
            return;

        var language = EntityManager.System<CFLanguageSystem>();
        if (language.TryGetSpoken(user, out var spoken) && !language.Understands(target, spoken.ID))
            return;

        args.Handled = true;
        var result = RollSkillAgainst(user, "Performance", CFAbility.Charisma, CFCraftingRules.LevelDc(combat.Level), out _);
        if (result.IsSuccess())
            GainPanache(user);

        ApplyShow(user, target, result);
    }

    public void ApplyShow(EntityUid user, EntityUid target, CFDegree degree)
    {
        var modifier = degree switch
        {
            CFDegree.CriticalSuccess => -2,
            CFDegree.Success => -1,
            CFDegree.CriticalFailure => 1,
            _ => 0,
        };
        if (modifier == 0)
            return;

        var audience = EnsureComp<CFShowAudienceComponent>(target);
        var now = _timing.CurTime;
        foreach (var (performer, bonus) in audience.Performers)
        {
            if (bonus.Until <= now || !Exists(performer))
                audience.Performers.Remove(performer);
        }
        audience.Performers[user] = (modifier, now + TimeSpan.FromSeconds(TurnSeconds));
    }

    private int ShowPenalty(EntityUid attacker, EntityUid target)
    {
        if (!TryComp(attacker, out CFShowAudienceComponent? audience))
            return 0;

        var worst = 0;
        foreach (var (performer, entry) in audience.Performers)
        {
            if (performer != target && entry.Until > _timing.CurTime)
                worst = Math.Min(worst, entry.Modifier);
        }
        return worst;
    }

    private int ShowBonus(EntityUid attacker, EntityUid target)
    {
        if (!TryComp(attacker, out CFShowAudienceComponent? audience)
            || !audience.Performers.TryGetValue(target, out var bonus)
            || bonus.Until <= _timing.CurTime || bonus.Modifier <= 0)
            return 0;

        return _bonuses.Total(attacker, CFBonusStat.AttackRoll, circumstanceFloor: 1)
            - _bonuses.Total(attacker, CFBonusStat.AttackRoll);
    }
}
