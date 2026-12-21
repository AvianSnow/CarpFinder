using System.Linq;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Classes;

public sealed partial class CFWandEffect : CFEffect
{
    [DataField(required: true)]
    public ProtoId<CFDamageTypePrototype> DamageType;

    [DataField]
    public bool Boosted;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target)
            return;

        if (Boosted)
            entities.System<CFWandSystem>().Discharge(args.User);

        var combat = entities.GetComponentOrNull<CFCombatantComponent>(target);
        var before = combat == null ? 0 : combat.CurrentHp + combat.TemporaryHp;
        new CFDamageEffect
        {
            DamageType = DamageType,
            Dice = 3,
            Die = Boosted ? 6 : 4,
            DiceEveryLevels = 2,
        }.Apply(entities, args);

        if (combat == null || before <= combat.CurrentHp + combat.TemporaryHp
            || args.Degree is not (CFDegree.Failure or CFDegree.CriticalFailure))
            return;

        switch (DamageType.Id)
        {
            case "Cold":
                entities.System<CFBonusSystem>().AddBonus(target, CFBonusStat.Speed, CFBonusType.Status, -10, 6f);
                break;
            case "Electricity":
                entities.System<CFConditionSystem>().ApplyCondition(target, CFConditionKind.OffGuard, 0, 12f, args.User, args.Dc);
                break;
            case "Fire":
                var dice = args.Degree == CFDegree.CriticalFailure ? 2 : 1;
                entities.System<CFBonusSystem>().AddPersistent(target, DamageType, dice, 10, 0, args.User);
                break;
        }
    }
}

/// <summary>Replace each short-range Fling Magic action with both adept elements. The wand holds one charge.</summary>
public sealed partial class CFWandSystem : EntitySystem
{
    public static readonly IReadOnlyList<string> Elements = new[] { "Fire", "Cold", "Electricity" };

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;

    public bool Upgrade(EntityUid mob, string second)
    {
        if (!Elements.Contains(second))
            return false;

        var old = new List<EntityUid>();
        string? first = null;
        ActionCooldown? cooldown = null;
        foreach (var action in _actions.GetActions(mob))
        {
            if (MetaData(action).EntityPrototype?.ID is not { } id)
                continue;

            foreach (var element in Elements)
            {
                if (id == "CFActFlingMagic" + element || id == "CFActFlingMagicBoosted" + element)
                {
                    if (id == "CFActFlingMagicBoosted" + element)
                        cooldown = action.Comp.Cooldown;
                    first = element;
                    old.Add(action);
                    break;
                }
            }
        }

        if (first == null || first == second)
            return false;

        foreach (var action in old)
            _actions.RemoveAction(mob, action);

        foreach (var element in new[] { first, second })
        {
            _features.GrantAction(mob, "CFActFlingMagicAdept" + element);
            _features.GrantAction(mob, "CFActFlingMagicAdeptBoosted" + element);
        }

        if (cooldown is { } active)
        {
            foreach (var action in Boosts(mob))
                _actions.SetCooldown(action.AsNullable(), active.Start, active.End);
        }

        return true;
    }

    public void Discharge(EntityUid user)
    {
        foreach (var action in Boosts(user))
            _actions.SetCooldown(action.AsNullable(), TimeSpan.FromSeconds(12));
    }

    private IEnumerable<Entity<ActionComponent>> Boosts(EntityUid user)
    {
        return _actions.GetActions(user).Where(action =>
            MetaData(action).EntityPrototype?.ID.StartsWith("CFActFlingMagicAdeptBoosted", StringComparison.Ordinal) == true);
    }
}
