using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;

namespace Content.Server.CF.Companions;

/// <summary>Train Animal (Player Core). A week of downtime is the character's daily job here.</summary>
public sealed partial class CFTrainedMountSystem
{
    private const float TrainSeconds = 12f;

    private static readonly VerbCategory Lessons = new("cf-train-animal-category", null);

    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    /// <summary>Whether the animal does this for this trainer without a check.</summary>
    public bool Knows(CFTrainedMountComponent animal, EntityUid user, CFAnimalOrder order)
        => animal.Lessons.TryGetValue(user, out var known) && known.Contains(order);

    private void AddLessons(Entity<CFTrainedMountComponent> ent, EntityUid user, GetVerbsEvent<Verb> args)
    {
        foreach (var order in Enum.GetValues<CFAnimalOrder>())
        {
            if (!CanTrain(user, ent, order))
                continue;

            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString($"cf-train-animal-{order.ToString().ToLowerInvariant()}"),
                Category = Lessons,
                Act = () => StartTraining(user, ent, order),
            });
        }
    }

    private bool CanTrain(EntityUid user, Entity<CFTrainedMountComponent> animal, CFAnimalOrder order)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.TrainAnimal == true
            && TryComp(user, out CFCombatantComponent? combat)
            && CFDefense.CanAttemptTrainedAction(_prototypes, combat, "Nature")
            && CompOrNull<CFSkillActionsComponent>(user)?.Worked != true
            && !Knows(animal.Comp, user, order) && CanOrder(user, animal)
            && !EntityManager.System<CFFightSystem>().IsFighting(user);
    }

    public bool StartTraining(EntityUid user, Entity<CFTrainedMountComponent> animal, CFAnimalOrder order)
    {
        if (!CanTrain(user, animal, order))
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TrainSeconds,
            new CFTrainAnimalDoAfterEvent { Order = (byte) order }, animal, animal)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2f,
        });
    }

    [SubscribeLocalEvent]
    private void OnTrained(Entity<CFTrainedMountComponent> ent, ref CFTrainAnimalDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !CanTrain(args.User, ent, (CFAnimalOrder) args.Order))
            return;

        args.Handled = true;
        Train(args.User, ent, (CFAnimalOrder) args.Order);
    }

    /// <summary>
    /// Nature against the animal's Will DC. A success teaches it the order, and a critical success leaves time for
    /// another job that day.
    /// </summary>
    public CFDegree Train(EntityUid user, Entity<CFTrainedMountComponent> animal, CFAnimalOrder order)
    {
        var degree = _conditions.RollSkill(user, animal, "Nature", CFAbility.Wisdom, CFDefenseType.Will);
        if (degree != CFDegree.CriticalSuccess)
        {
            var skills = EnsureComp<CFSkillActionsComponent>(user);
            skills.Worked = true;
            Dirty(user, skills);
        }

        if (degree.IsSuccess())
        {
            if (!animal.Comp.Lessons.TryGetValue(user, out var known))
                animal.Comp.Lessons[user] = known = new HashSet<CFAnimalOrder>();
            known.Add(order);
        }

        _popup.PopupEntity(Loc.GetString(degree.IsSuccess() ? "cf-train-animal-done" : "cf-train-animal-failed"), animal, user);
        return degree;
    }
}
