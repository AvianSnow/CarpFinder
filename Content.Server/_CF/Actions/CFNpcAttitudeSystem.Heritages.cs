using Content.Shared.Body.Systems;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    private static readonly ProtoId<CFTraitPrototype> Fey = "Fey";
    private static readonly ProtoId<CFTraitPrototype> Dragon = "Dragon";
    private static readonly ProtoId<CFTraitPrototype> Goblin = "Goblin";
    private static readonly ProtoId<CFFeatPrototype> Fellowship = "CFFeyFellowship";
    private static readonly ProtoId<CFFeatPrototype> Sycophant = "CFDraconicSycophant";
    private static readonly ProtoId<CFHeritagePrototype> Sweetbreath = "SweetbreathKholo";
    private static readonly ProtoId<CFHeritagePrototype> Runtboss = "RuntbossHobgoblin";

    /// <summary>A conversation takes place at speaking distance. Sealed breathing equipment blocks scent.</summary>
    public int ImpressionBonus(EntityUid user, EntityUid target, string skill)
    {
        if (CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage != Sweetbreath)
            return skill == "Performance" ? VoiceBonus(user, skill) : 0;

        var internals = EntityManager.System<SharedInternalsSystem>();
        if (internals.AreInternalsWorking(user) || internals.AreInternalsWorking(target))
            return 0;

        return _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill, circumstanceFloor: 1)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill);
    }

    /// <summary>Someone who expects to be treated as a person of rank: a shopkeeper with a shop of its own, or a tribe's leader.</summary>
    public bool OfStanding(EntityUid target)
    {
        return HasComp<CFShopkeeperComponent>(target)
            || _tribes.TryGetTribe(target, out var tribe) && tribe.Comp.Leader == target;
    }

    /// <summary>Diplomacy, or Society with Courtly Graces on someone of standing when the character is better at it.</summary>
    public string ImpressionSkill(EntityUid user, EntityUid target, out CFAbility ability)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.CourtlyGraces == true && OfStanding(target)
            && _conditions.SkillCheckModifier(user, "Society", CFAbility.Intelligence)
            > _conditions.SkillCheckModifier(user, "Diplomacy", CFAbility.Charisma))
        {
            ability = CFAbility.Intelligence;
            return "Society";
        }

        ability = CFAbility.Charisma;
        return "Diplomacy";
    }

    /// <summary>Glad-Hand is better when both apply. The ancestry option is voluntary because of its penalty.</summary>
    public bool CanGreetQuickly(EntityUid user, EntityUid target)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.GladHand == true || !TryComp(target, out CFTraitComponent? traits))
            return false;

        var features = EntityManager.System<CFCharacterFeatureSystem>();
        return traits.HasTrait(Fey) && features.HasFeat(user, Fellowship)
            || traits.HasTrait(Dragon) && features.HasFeat(user, Sycophant);
    }

    public CFDegree CoercionResult(EntityUid user, EntityUid target, CFDegree degree)
    {
        if (degree == CFDegree.Failure && CompOrNull<CFCombatOptionsComponent>(target)?.HaughtyObstinacy == true)
            return CFDegree.CriticalFailure;

        if (CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage != Runtboss
            || CompOrNull<CFTraitComponent>(target)?.HasTrait(Goblin) != true)
            return degree;

        return degree switch
        {
            CFDegree.Success => CFDegree.CriticalSuccess,
            CFDegree.CriticalFailure => CFDegree.Failure,
            _ => degree,
        };
    }
}
