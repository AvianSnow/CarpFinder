using System.Linq;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

public sealed partial class CFCharacterFeatureSystem
{
    public void GrantDream(EntityUid mob, string source, CFSpriteDream ability)
    {
        EnsureComp<CFCharacterFeaturesComponent>(mob).Dreams.Add((source, ability));
    }

    public bool HasDream(EntityUid mob, CFSpriteDream ability)
    {
        return TryComp(mob, out CFCharacterFeaturesComponent? features)
            && features.Dreams.Any(grant => grant.Ability == ability);
    }

    private const string ArmamentsSource = "feat:CFWitchsArmaments";

    /// <summary>A stronger attack can win the default Strike without taking away hair maneuvers.</summary>
    public bool HasLivingHair(EntityUid user)
    {
        return !HasComp<CFBattleFormComponent>(user) && !HasComp<CFFormAttackComponent>(user)
            && TryComp(user, out CFCharacterFeaturesComponent? features)
            && features.NaturalAttacks.Any(entry => entry.Source == ArmamentsSource + ":pick:ArmamentHair"
                && entry.Attack.Trip && entry.Attack.Disarm);
    }

    private void TrackAttack(EntityUid mob, string source, CFGrantUnarmedAttack attack)
    {
        var features = Comp<CFCharacterFeaturesComponent>(mob);
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        features.OriginalAttack ??= new CFGrantUnarmedAttack
        {
            Dice = options.NaturalDice,
            Die = options.NaturalDie,
            DamageType = options.NaturalType,
            Finesse = options.NaturalFinesse,
            Agile = options.NaturalAgile,
            Trip = options.NaturalTrip,
            Disarm = options.NaturalDisarm,
            Deadly = options.NaturalDeadly,
            Versatile = options.NaturalVersatile,
        };
        features.NaturalAttacks.Add((source, attack));
    }

    private void RestoreAttacks(EntityUid mob, CFCharacterFeaturesComponent features,
        CFCombatOptionsComponent options, HashSet<string> removed)
    {
        if (features.OriginalAttack is not { } original
            || features.NaturalAttacks.RemoveAll(entry => removed.Contains(entry.Source)) == 0)
            return;

        options.NaturalDice = original.Dice;
        options.NaturalDie = original.Die;
        options.NaturalType = original.DamageType;
        options.NaturalFinesse = original.Finesse;
        options.NaturalAgile = original.Agile;
        options.NaturalTrip = original.Trip;
        options.NaturalDisarm = original.Disarm;
        options.NaturalDeadly = original.Deadly;
        options.NaturalVersatile = original.Versatile;
        Dirty(mob, options);
        foreach (var (source, attack) in features.NaturalAttacks)
            attack.Apply(EntityManager, new CFGrantArgs(mob, source));
        if (features.NaturalAttacks.Count == 0)
            features.OriginalAttack = null;
    }

    private void TrackSenses(EntityUid mob, string source, CFGrant grant)
    {
        var features = Comp<CFCharacterFeaturesComponent>(mob);
        switch (grant)
        {
            case CFGrantSense { Sense: CFSense.Darkvision }:
                features.OriginalDarkvision ??= CompOrNull<CFSensesComponent>(mob)?.Darkvision == true;
                break;
            case CFGrantSense { Sense: CFSense.LowLightVision }:
                features.OriginalLowLight ??= CompOrNull<CFSensesComponent>(mob)?.LowLightVision == true;
                break;
            case CFGrantLight:
                if (!features.SensoryGrants.Any(entry => entry.Grant is CFGrantLight)
                    && EntityManager.System<SharedPointLightSystem>().TryGetLight(mob, out var light))
                    features.OriginalLight = (light.Radius, light.Energy, light.Color, light.CastShadows, light.Enabled);
                break;
            case CFGrantSeek:
                if (!features.SensoryGrants.Any(entry => entry.Grant is CFGrantSeek)
                    && TryComp(mob, out CFSeekSenseComponent? seek))
                {
                    features.OriginalSeek = new CFGrantSeek
                    {
                        Bonus = seek.SeekBonus,
                        RangeFeet = seek.RangeFeet,
                        Hearing = seek.Hearing,
                        HiddenFlatDc = seek.HiddenFlatDc,
                        ConcealedFlatDc = seek.ConcealedFlatDc,
                        Traits = new(seek.Traits),
                    };
                }
                break;
            default:
                return;
        }
        features.SensoryGrants.Add((source, grant));
    }

    // Only retire class feats whose complete effect can be removed and re-granted by source.
    private static bool ReversibleClassFeat(CFFeatPrototype feat)
        => (feat.Class != null || feat.Classes.Count != 0)
            && feat.Choices.Count == 0 && feat.Grants.Count != 0
            && feat.Grants.All(grant => grant is CFGrantAction
                || grant is CFGrantOption { Option: { } option, PointMark: null } && SimpleOptions.ContainsKey(option));

    /// <summary>Remove obsolete grants before a level-one build is applied to an existing body.</summary>
    public void ReconcileBuild(EntityUid mob, string? ancestry, string? heritage, string? classId,
        IReadOnlyList<CFFeatPrototype> feats, bool darkvision, IReadOnlyList<CFClassChoicePrototype> choices)
    {
        const string vision = "body:darkvision";
        EntityManager.System<CFManeuverSystem>().CancelFlurry(mob);
        // A zero-distance result cancels a destination even if the build keeps the same action.
        var cancelDance = default(CFLeadingDanceMoveEvent);
        RaiseLocalEvent(mob, ref cancelDance);
        RemComp<CFTopplePendingComponent>(mob);
        var features = EnsureComp<CFCharacterFeaturesComponent>(mob);
        // An active form holds a snapshot of the old attack. Restore it before replacing the build,
        // so the form cannot bring a retired armament back when it eventually expires.
        if (features.Applied.Contains(ArmamentsSource) || feats.Any(feat => feat.ID == "CFWitchsArmaments"))
        {
            if (HasComp<CFBattleFormComponent>(mob))
                EntityManager.System<CFBattleFormSystem>().End(mob);
            if (HasComp<CFFormAttackComponent>(mob))
                EntityManager.System<CFApparitionSystem>().EndForm(mob);
        }

        var removed = new HashSet<string>();
        foreach (var source in features.Applied)
        {
            // The feat can stay selected while its named option changes. Retire both levels of the grant.
            if (source == ArmamentsSource || source.StartsWith(ArmamentsSource + ":pick:", StringComparison.Ordinal))
                removed.Add(source);

            const string choicePrefix = "choice:";
            if (source.StartsWith(choicePrefix, StringComparison.Ordinal)
                && _prototypes.TryIndex<CFClassChoicePrototype>(source[choicePrefix.Length..], out var choice)
                && choice.Class.Id == "Swashbuckler" && !choices.Any(current => current.ID == choice.ID))
                removed.Add(source);

            if (source.StartsWith("ancestry:", StringComparison.Ordinal) && source != $"ancestry:{ancestry}"
                || source.StartsWith("heritage:", StringComparison.Ordinal) && source != $"heritage:{heritage}"
                || source == vision && !darkvision)
                removed.Add(source);

            const string taken = "featTaken:";
            if (!source.StartsWith(taken, StringComparison.Ordinal))
                continue;
            var id = source[taken.Length..];
            // The class spellbook is recreated on every build and the chosen cantrip may change.
            if (id == "CFKitsuneSpellFamiliarity")
                EntityManager.System<CFSpellbookSystem>().RemoveEntry(mob, "innate:Kitsune");
            // The first four are given again on every build, because their pick may have changed.
            if (id is "CFAssurance" or "CFSpecialtyCrafting" or "CFTerrainExpertise" or "CFAdditionalLore" or "CFKitsuneSpellFamiliarity" or "CFAdaptedCantrip" or "CFAdaptiveAdept" or "CFWitchsArmaments"
                || _prototypes.TryIndex<CFFeatPrototype>(id, out var feat)
                && (feat.Ancestry != null || id is "CFSteadyBalance" or "CFStudentOfTheCanon"
                    or "CFDirtyTrick" or "CFFascinatingPerformance" or "CFBonMot"
                    || ReversibleSkillFeat(feat) || ReversibleClassFeat(feat))
                && !feats.Any(current => current.ID == id))
            {
                removed.Add(source);
                removed.Add($"feat:{id}");
            }
        }

        EntityManager.System<CFSkillFeatSystem>().Clear(mob);
        if (TryComp(mob, out CFCombatantComponent? lore))
            lore.AdditionalLore = false;

        ReconcileClass(mob, features, classId, removed);
        if (removed.Count > 0)
        {
            // SelectedFeats includes grants from another feat, e.g. Uncanny Agility.
            // Terrain-specific balance bonuses are independent of Steady Balance.
            if (removed.Contains("feat:CFSteadyBalance") && TryComp(mob, out CFTerrainWalkerComponent? walker))
                walker.SteadyBalance = false;
            if (removed.Contains("feat:CFSevenChangesPerformance") && !feats.Any(current => current.ID == "CFQuickDisguise"))
            {
                removed.Add("feat:CFQuickDisguise");
                removed.Add("featTaken:CFQuickDisguise");
            }
            if (removed.Contains("feat:CFCleverImproviser") && TryComp(mob, out CFCombatantComponent? combat))
            {
                combat.CleverImproviser = false;
                if (!feats.Any(current => current.ID == "CFUntrainedImprovisation"))
                {
                    combat.UntrainedImprovisation = false;
                    removed.Add("feat:CFUntrainedImprovisation");
                    removed.Add("featTaken:CFUntrainedImprovisation");
                }
                Dirty(mob, combat);
            }
            // Retired class features and styles are reversible. SelectedFeats includes their free feats.
            features.RetiredSources.UnionWith(removed.Where(source =>
                !source.StartsWith("featTaken:", StringComparison.Ordinal) && !source.StartsWith("class:", StringComparison.Ordinal)
                && !source.StartsWith("choice:", StringComparison.Ordinal)));
            features.Applied.ExceptWith(removed);
            features.Dreams.RemoveWhere(grant => removed.Contains(grant.Source));
            if (TryComp(mob, out CFCombatOptionsComponent? options))
            {
                RestoreAttacks(mob, features, options, removed);
            }
            RemoveCombatGrants(mob, features, removed);
            EntityManager.System<CFWhileBonusSystem>().RemovePanacheGrants(mob, removed);
            RestoreSenses(mob, features, removed);
        }
        if (darkvision && !features.Applied.Contains(vision))
            Apply(mob, new CFGrant[] { new CFGrantSense { Sense = CFSense.Darkvision } }, vision);
    }

    public static bool CanPrepareFeat(CFFeatPrototype feat)
        => !feat.PendingAction && feat.TrainedSkills.Count == 0 && feat.Lores.Count == 0
            && feat.NaturalDie == 0 && feat.SpeedBonus == 0 && ReversibleClassFeat(feat);

    /// <summary>A skill feat that is one flag comes off with the background or slot that gave it.</summary>
    private static bool ReversibleSkillFeat(CFFeatPrototype feat)
        => CanRetrainFeat(feat) || feat.ID == "CFRecognizeSpell";

    private const string DailySource = "daily:CombatFlexibility";

    /// <summary>Grant a prepared feat without adding a permanent featTaken marker.</summary>
    public void SetDailyFeat(EntityUid mob, CFExperienceComponent xp, CFFeatPrototype? feat)
    {
        if (xp.DailyFeat == feat?.ID || feat != null && !CanPrepareFeat(feat))
            return;

        var features = EnsureComp<CFCharacterFeaturesComponent>(mob);
        if (features.Applied.Remove(DailySource))
            RemoveCombatGrants(mob, features, new HashSet<string> { DailySource });
        xp.DailyFeat = feat?.ID;
        if (feat != null)
            Apply(mob, feat.Grants, DailySource);
        Dirty(mob, xp);
    }

    private void RemoveCombatGrants(EntityUid mob, CFCharacterFeaturesComponent features, HashSet<string> removed)
    {
        if (TryComp(mob, out CFCombatOptionsComponent? options))
        {
            foreach (var (option, sources) in features.OptionSources.ToArray())
            {
                if (!SimpleOptions.ContainsKey(option))
                    continue;
                sources.ExceptWith(removed);
                if (sources.Count != 0)
                    continue;

                features.OptionSources.Remove(option);
                RemoveOption(mob, options, option);
            }
        }
        foreach (var (uid, sources) in features.ActionSources.ToArray())
        {
            sources.ExceptWith(removed);
            if (sources.Count != 0)
                continue;
            features.ActionSources.Remove(uid);
            if (Deleted(uid))
                continue;
            if (CompOrNull<CFActiveStanceComponent>(mob)?.Stance is { } stance &&
                stance.Id == MetaData(uid).EntityPrototype?.ID)
                EntityManager.System<CFStanceSystem>().Leave(mob);
            _actions.RemoveAction(mob, uid);
            QueueDel(uid);
        }
    }

    private void RestoreSenses(EntityUid mob, CFCharacterFeaturesComponent features, HashSet<string> removed)
    {
        var grants = features.SensoryGrants;
        var old = grants.Where(entry => removed.Contains(entry.Source)).Select(entry => entry.Grant).ToArray();
        grants.RemoveAll(entry => removed.Contains(entry.Source));
        if (old.Any(grant => grant is CFGrantSense) && TryComp(mob, out CFSensesComponent? senses))
        {
            if (features.OriginalDarkvision is { } dark)
                senses.Darkvision = dark || senses.GreaterDarkvision
                    || grants.Any(entry => entry.Grant is CFGrantSense { Sense: CFSense.Darkvision });
            if (features.OriginalLowLight is { } low)
                senses.LowLightVision = low || grants.Any(entry => entry.Grant is CFGrantSense { Sense: CFSense.LowLightVision });
            Dirty(mob, senses);
            RefreshVision(mob);
        }
        if (old.Any(grant => grant is CFGrantSeek))
        {
            RemComp<CFSeekSenseComponent>(mob);
            features.OriginalSeek?.Apply(EntityManager, new CFGrantArgs(mob, "body"));
            foreach (var (source, grant) in grants)
            {
                if (grant is CFGrantSeek)
                    grant.Apply(EntityManager, new CFGrantArgs(mob, source));
            }
            if (!grants.Any(entry => entry.Grant is CFGrantSeek))
                features.OriginalSeek = null;
        }
        if (!old.Any(grant => grant is CFGrantLight))
            return;

        var lights = EntityManager.System<SharedPointLightSystem>();
        var (lightSource, remaining) = grants.LastOrDefault(entry => entry.Grant is CFGrantLight);
        if (remaining != null)
            remaining.Apply(EntityManager, new CFGrantArgs(mob, lightSource));
        else if (features.OriginalLight is { } original)
        {
            var light = lights.EnsureLight(mob);
            lights.SetRadius(mob, original.Radius, light);
            lights.SetEnergy(mob, original.Energy, light);
            lights.SetColor(mob, original.Color, light);
            lights.SetCastShadows(mob, original.CastShadows, light);
            lights.SetEnabled(mob, original.Enabled, light);
            features.OriginalLight = null;
        }
        else if (lights.TryGetLight(mob, out var current))
        {
            lights.SetEnabled(mob, false, current);
            RemComp(mob, current);
        }
        EntityManager.System<CFLightSystem>().Forget();
    }
}
