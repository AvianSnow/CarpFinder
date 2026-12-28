using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;

namespace Content.Shared.CF.Character;

public sealed partial class CFCharacterFeatureSystem
{
    // Independent flags and the three skill actions below can be taken back without changing other character benefits.
    private static readonly Dictionary<CFCombatOption, Action<CFCombatOptionsComponent, bool>> SimpleOptions = new()
    {
        [CFCombatOption.PanacheStyle] = (c, value) => c.PanacheStyle = value,
        [CFCombatOption.WitPanache] = (c, value) => c.WitPanache = value,
        [CFCombatOption.RascalPanache] = (c, value) => c.RascalPanache = value,
        [CFCombatOption.Battledancer] = (c, value) => c.Battledancer = value,
        [CFCombatOption.PanacheDiversion] = (c, value) => c.PanacheDiversion = value,
        [CFCombatOption.PanacheManeuvers] = (c, value) => c.PanacheManeuvers = value,
        [CFCombatOption.AcrobaticPerformer] = (c, value) => c.AcrobaticPerformer = value,
        [CFCombatOption.BattleMedicine] = (c, value) => c.BattleMedicine = value,
        [CFCombatOption.ContinualRecovery] = (c, value) => c.ContinualRecovery = value,
        [CFCombatOption.GladHand] = (c, value) => c.GladHand = value,
        [CFCombatOption.LieToMe] = (c, value) => c.LieToMe = value,
        [CFCombatOption.WolfInSheepsClothing] = (c, value) => c.WolfInSheepsClothing = value,
        [CFCombatOption.StormBorn] = (c, value) => c.StormBorn = value,
        [CFCombatOption.AnthropomorphicShape] = (c, value) => c.AnthropomorphicShape = value,
        [CFCombatOption.ScoundrelsSurprise] = (c, value) => c.ScoundrelsSurprise = value,
        [CFCombatOption.GroupImpression] = (c, value) => c.GroupImpression = value,
        [CFCombatOption.GroupCoercion] = (c, value) => c.GroupCoercion = value,
        [CFCombatOption.QuickCoercion] = (c, value) => c.QuickCoercion = value,
        [CFCombatOption.CooperativeNature] = (c, value) => c.CooperativeNature = value,
        [CFCombatOption.HaughtyObstinacy] = (c, value) => c.HaughtyObstinacy = value,
        [CFCombatOption.SenseAllies] = (c, value) => c.SenseAllies = value,
        [CFCombatOption.VulpineScamper] = (c, value) => c.VulpineScamper = value,
        [CFCombatOption.ViciousSwing] = (c, value) => c.ViciousSwing = value,
        [CFCombatOption.Bravery] = (c, value) => c.Bravery = value,
        [CFCombatOption.ReactiveStrike] = (c, value) => c.ReactiveStrike = value,
        [CFCombatOption.ShieldBlock] = (c, value) => c.ShieldBlock = value,
        [CFCombatOption.WeaponSpecialization] = (c, value) => c.WeaponSpecialization = value,
        [CFCombatOption.LastingCoercion] = (c, value) => c.LastingCoercion = value,
        [CFCombatOption.CharmingLiar] = (c, value) => c.CharmingLiar = value,
        [CFCombatOption.Hobnobber] = (c, value) => c.Hobnobber = value,
        [CFCombatOption.ImpressivePerformance] = (c, value) => c.ImpressivePerformance = value,
        [CFCombatOption.LengthyDiversion] = (c, value) => c.LengthyDiversion = value,
        [CFCombatOption.QuickDisguise] = (c, value) => c.QuickDisguise = value,
        [CFCombatOption.StudentOfTheCanon] = (c, value) => c.StudentOfTheCanon = value,
        [CFCombatOption.AggressiveBlock] = (c, value) => c.AggressiveBlock = value,
        [CFCombatOption.DoubleSlice] = (c, value) => c.DoubleSlice = value,
        [CFCombatOption.ExactingStrike] = (c, value) => c.ExactingStrike = value,
        [CFCombatOption.FreeStepWithShield] = (c, value) => c.FreeStepWithShield = value,
        [CFCombatOption.PowerfulShove] = (c, value) => c.PowerfulShove = value,
        [CFCombatOption.ReactiveShield] = (c, value) => c.ReactiveShield = value,
        [CFCombatOption.SnaggingStrike] = (c, value) => c.SnaggingStrike = value,
        [CFCombatOption.BladeBrake] = (c, value) => c.BladeBrake = value,
        [CFCombatOption.CheatersAlwaysProsper] = (c, value) => c.CheatersAlwaysProsper = value,
        [CFCombatOption.Flurry] = (c, value) => c.Flurry = value,
        [CFCombatOption.PowerfulFist] = (c, value) => c.PowerfulFist = value,
        [CFCombatOption.StunningBlows] = (c, value) => c.StunningBlows = value,
        [CFCombatOption.QuickShieldBlock] = (c, value) => c.QuickShieldBlock = value,
        [CFCombatOption.CrashingSlam] = (c, value) => c.CrashingSlam = value,
        [CFCombatOption.TacticalReflexes] = (c, value) => c.TacticalReflexes = value,
        [CFCombatOption.MagicalShorthand] = (c, value) => c.MagicalShorthand = value,
        [CFCombatOption.QuickIdentification] = (c, value) => c.QuickIdentification = value,
        [CFCombatOption.AssuredIdentification] = (c, value) => c.AssuredIdentification = value,
        [CFCombatOption.Songbird] = (c, value) => c.Songbird = value,
        [CFCombatOption.Diehard] = (c, value) => c.Diehard = value,
        [CFCombatOption.Forager] = (c, value) => c.Forager = value,
        [CFCombatOption.Warmarch] = (c, value) => c.Warmarch = value,
        [CFCombatOption.HeftyHauler] = (c, value) => c.HeftyHauler = value,
        [CFCombatOption.IntimidatingGlare] = (c, value) => c.IntimidatingGlare = value,
        [CFCombatOption.NaturalMedicine] = (c, value) => c.NaturalMedicine = value,
        [CFCombatOption.Pickpocket] = (c, value) => c.Pickpocket = value,
        [CFCombatOption.PlantEvidence] = (c, value) => c.PlantEvidence = value,
        [CFCombatOption.Mug] = (c, value) => c.Mug = value,
        [CFCombatOption.Sabotage] = (c, value) => c.Sabotage = value,
        [CFCombatOption.PowerfulLeap] = (c, value) => c.PowerfulLeap = value,
        [CFCombatOption.QuickJump] = (c, value) => c.QuickJump = value,
        [CFCombatOption.QuickRepair] = (c, value) => c.QuickRepair = value,
        [CFCombatOption.QuickSqueeze] = (c, value) => c.QuickSqueeze = value,
        [CFCombatOption.AnimalEmpathy] = (c, value) => c.AnimalEmpathy = value,
        [CFCombatOption.PlantEmpathy] = (c, value) => c.PlantEmpathy = value,
        [CFCombatOption.ZoophonicCommunication] = (c, value) => c.ZoophonicCommunication = value,
        [CFCombatOption.ZoophonicComposition] = (c, value) => c.ZoophonicComposition = value,
        [CFCombatOption.Ride] = (c, value) => c.Ride = value,
        [CFCombatOption.RobustRecovery] = (c, value) => c.RobustRecovery = value,
        [CFCombatOption.TitanWrestler] = (c, value) => c.TitanWrestler = value,
        [CFCombatOption.Streetwise] = (c, value) => c.Streetwise = value,
        [CFCombatOption.DubiousKnowledge] = (c, value) => c.DubiousKnowledge = value,
        [CFCombatOption.ExperiencedProfessional] = (c, value) => c.ExperiencedProfessional = value,
        [CFCombatOption.CraftersAppraisal] = (c, value) => c.CraftersAppraisal = value,
        [CFCombatOption.ExperiencedTracker] = (c, value) => c.ExperiencedTracker = value,
        [CFCombatOption.CombatClimber] = (c, value) => c.CombatClimber = value,
        [CFCombatOption.RiskySurgery] = (c, value) => c.RiskySurgery = value,
        [CFCombatOption.BargainHunter] = (c, value) => c.BargainHunter = value,
        [CFCombatOption.RecognizeSpell] = (c, value) => c.RecognizeSpell = value,
        [CFCombatOption.OddityIdentification] = (c, value) => c.OddityIdentification = value,
        [CFCombatOption.TrainAnimal] = (c, value) => c.TrainAnimal = value,
        [CFCombatOption.CourtlyGraces] = (c, value) => c.CourtlyGraces = value,
        [CFCombatOption.ExperiencedSmuggler] = (c, value) => c.ExperiencedSmuggler = value,
    };

    private static bool RetrainableAction(string id)
        => id is "CFActBonMot" or "CFActDirtyTrick" or "CFActFascinatingPerformance";

    public static bool CanRetrainFeat(CFFeatPrototype feat)
    {
        return feat.Category is CFFeatCategory.Skill or CFFeatCategory.General
            && !feat.PendingAction && feat.TrainedSkills.Count == 0 && feat.Lores.Count == 0
            && feat.Choices.Count == 0 && feat.NaturalDie == 0 && feat.SpeedBonus == 0
            && (feat.Grants is [CFGrantOption { Option: { } option, PointMark: null }]
                && option is not (CFCombatOption.AggressiveBlock or CFCombatOption.DoubleSlice or CFCombatOption.ExactingStrike
                    or CFCombatOption.FreeStepWithShield or CFCombatOption.PowerfulShove or CFCombatOption.ReactiveShield
                    or CFCombatOption.SnaggingStrike or CFCombatOption.BladeBrake
                    or CFCombatOption.Flurry or CFCombatOption.PowerfulFist or CFCombatOption.StunningBlows)
                && CFReactionSystem.BuiltIn(option) == null && SimpleOptions.ContainsKey(option)
                || feat.Grants is [CFGrantAction action] && RetrainableAction(action.Action.Id));
    }

    /// <summary>Remove only this feat's contribution. Another source can still keep the flag or action.</summary>
    public bool ReplaceFeat(EntityUid mob, CFFeatPrototype before, CFFeatPrototype after)
    {
        if (!CanRetrainFeat(before) || !CanRetrainFeat(after)
            || !TryComp(mob, out CFCharacterFeaturesComponent? features)
            || !TryComp(mob, out CFCombatOptionsComponent? options)
            || !features.Applied.Contains($"featTaken:{before.ID}")
            || features.Applied.Contains($"featTaken:{after.ID}"))
            return false;

        var source = $"feat:{before.ID}";
        if (before.Grants[0] is CFGrantAction action)
        {
            if (!RemoveActionSource(mob, features, action.Action.Id, source))
                return false;
        }
        else
        {
            if (before.Grants[0] is not CFGrantOption { Option: { } option }
                || !features.OptionSources.TryGetValue(option, out var sources) || !sources.Remove(source))
                return false;

            if (sources.Count == 0)
            {
                features.OptionSources.Remove(option);
                RemoveOption(mob, options, option);
            }
        }

        features.Applied.Remove($"featTaken:{before.ID}");
        features.Applied.Remove(source);
        ApplyFeat(mob, after);
        return true;
    }

    private bool RemoveActionSource(EntityUid mob, CFCharacterFeaturesComponent features, string id, string source)
    {
        foreach (var action in _actions.GetActions(mob))
        {
            if (MetaData(action).EntityPrototype?.ID != id
                || !features.ActionSources.TryGetValue(action.Owner, out var grants)
                || !grants.Remove(source))
                continue;

            if (grants.Count == 0)
            {
                features.ActionSources.Remove(action.Owner);
                _actions.RemoveAction(mob, action.Owner);
                QueueDel(action.Owner);
            }
            return true;
        }

        return false;
    }
}
