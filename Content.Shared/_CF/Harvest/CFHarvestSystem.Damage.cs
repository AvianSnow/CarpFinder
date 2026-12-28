using Content.Shared.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Harvest;

public sealed partial class CFHarvestSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;

    /// <summary>
    /// Every damage type a monster deals: its Strikes and what they add, its breath, spells and other actions, and
    /// poison for venom.
    /// </summary>
    private HashSet<string> DamageDealt(EntityUid monster, List<string> strikes)
    {
        var dealt = new HashSet<string>(strikes);
        if (TryComp(monster, out CFMonsterAttacksComponent? attacks))
        {
            foreach (var attack in attacks.Attacks)
            {
                Collect(attack.OnHit, dealt);
            }
        }

        if (TryComp(monster, out CFStrikeRiderComponent? rider))
            Collect(rider.OnHit, dealt);

        foreach (var action in _actions.GetActions(monster))
        {
            if (!TryComp(action, out CFDegreeEffectsComponent? effects))
                continue;

            Collect(effects.Effects, dealt);
            Collect(effects.Landed, dealt);
            Collect(effects.CriticalSuccess, dealt);
            Collect(effects.Success, dealt);
            Collect(effects.Failure, dealt);
            Collect(effects.CriticalFailure, dealt);
        }

        return dealt;
    }

    private void Collect(List<CFEffect> effects, HashSet<string> dealt)
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case CFDamageEffect damage:
                    dealt.Add(damage.DamageType.Id);
                    if (damage.PersistentType is { } lasting)
                        dealt.Add(lasting.Id);
                    break;
                case CFExposeAfflictionEffect exposure
                    when _prototypes.TryIndex(exposure.Affliction, out var affliction) && affliction.Traits.Contains("Poison"):
                    dealt.Add("Poison");
                    break;
                case CFSaveOrEffect save:
                    Collect(save.Success, dealt);
                    Collect(save.Failure, dealt);
                    Collect(save.CriticalFailure, dealt);
                    break;
            }
        }
    }
}
