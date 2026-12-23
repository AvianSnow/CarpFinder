using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

[RegisterComponent]
public sealed partial class CFTomeTrainingComponent : Component
{
    public TimeSpan NextCheck;
    public bool Recalled;
    public EntityUid? Insight;
}

/// <summary>Daily training lasts only while a tome is carried. It never satisfies permanent prerequisites.</summary>
public sealed partial class CFTomeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private CFImplementSystem _implements = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFTomeTrainingComponent, CFCombatantComponent, CFExperienceComponent>();
        while (query.MoveNext(out var user, out var tome, out var combat, out var xp))
        {
            if (tome.NextCheck > now)
                continue;

            tome.NextCheck = now + TimeSpan.FromSeconds(0.25);
            var first = string.Empty;
            var second = string.Empty;
            if (CarriesTome(user))
            {
                foreach (var pick in xp.OptionPicks)
                {
                    if (!CFOptionChoices.IsTome(pick.Source))
                        continue;

                    if (pick.Slot == 0)
                        first = pick.Value;
                    else if (pick.Slot == 1)
                        second = pick.Value;
                }
            }

            var adept = CompOrNull<CFCombatOptionsComponent>(user)?.AdeptImplement == CFImplementKind.Tome;
            var firstRank = Rank(combat.Level, adept, true);
            var secondRank = Rank(combat.Level, adept, false);
            var changed = false;
            for (var i = combat.TemporarySkills.Count - 1; i >= 0; i--)
            {
                var current = combat.TemporarySkills[i];
                if (!current.FromTome)
                    continue;

                if (current.Skill == first && current.Rank == firstRank)
                    first = string.Empty;
                else if (current.Skill == second && current.Rank == secondRank)
                    second = string.Empty;
                else
                {
                    combat.TemporarySkills.RemoveAt(i);
                    changed = true;
                }
            }

            changed |= Lend(combat, first, firstRank);
            changed |= Lend(combat, second, secondRank);
            if (changed)
                Dirty(user, combat);
        }
    }

    private static CFProficiencyRank Rank(int level, bool adept, bool first)
    {
        if (adept && level >= (first ? 7 : 9))
            return CFProficiencyRank.Master;

        return level >= (first ? 3 : 5) ? CFProficiencyRank.Expert : CFProficiencyRank.Trained;
    }

    private static bool Lend(CFCombatantComponent combat, string skill, CFProficiencyRank rank)
    {
        if (skill.Length == 0)
            return false;

        combat.TemporarySkills.Add(new CFTemporarySkill
        {
            Skill = skill,
            Rank = rank,
            FromTome = true,
        });
        return true;
    }

    private bool CarriesTome(EntityUid item)
    {
        if (!TryComp(item, out ContainerManagerComponent? manager))
            return false;

        foreach (var container in _containers.GetAllContainers(item, manager))
        {
            foreach (var inner in container.ContainedEntities)
            {
                if (CompOrNull<CFImplementComponent>(inner)?.Kind == CFImplementKind.Tome || CarriesTome(inner))
                    return true;
            }
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnRefill(Entity<CFTomeTrainingComponent> ent, ref CFTurnRefilledEvent args)
    {
        ent.Comp.Recalled = false;
        ent.Comp.Insight = null;
    }

    public bool CanRecall(EntityUid user)
    {
        return TryComp(user, out CFTomeTrainingComponent? tome) && !tome.Recalled
               && CompOrNull<CFCombatOptionsComponent>(user)?.AdeptImplement == CFImplementKind.Tome
               && _implements.IsHolding(user, CFImplementKind.Tome);
    }

    public bool TryRecall(EntityUid user)
    {
        if (!CanRecall(user))
            return false;

        Comp<CFTomeTrainingComponent>(user).Recalled = true;
        return true;
    }

    public bool TakeInsight(EntityUid user, EntityUid target)
    {
        if (!TryComp(user, out CFTomeTrainingComponent? tome) || tome.Insight != target)
            return false;

        tome.Insight = null;
        return true;
    }
}
