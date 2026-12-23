using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.Rest;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFFighterRepertoireTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    // Keep an independent list so deleting or misclassifying a prototype cannot silently shrink coverage.
    private static readonly Dictionary<int, string[]> Roster = new()
    {
        [1] = new[]
        {
            "CFCombatAssessmentFighter", "CFDoubleSlice", "CFExactingStrike", "CFPointBlankStance",
            "CFReactiveShieldFighter", "CFSnaggingStrike", "CFSuddenChargeFighter", "CFViciousSwing",
        },
        [2] = new[]
        {
            "CFAggressiveBlockFighter", "CFAssistingShot", "CFBladeBrake", "CFBrutishShove", "CFCombatGrab",
            "CFDuelingParry", "CFIntimidatingStrikeFighter", "CFLightningSwapFighter", "CFLunge",
            "CFReboundingToss", "CFSleekReposition",
        },
        [4] = new[]
        {
            "CFBarrelingChargeFighter", "CFCheatersAlwaysProsper", "CFDoubleShot", "CFDualHandedAssault",
            "CFHaftStrikerStanceFighter", "CFPartingShot", "CFPowerfulShove", "CFQuickReversal",
            "CFShieldedStride", "CFSlamDown", "CFSwipeFighter", "CFTwinParryFighter",
        },
        [6] = new[] { "CFDisarmingStance" },
        [8] = new[] { "CFQuickShieldBlock" },
        [10] = new[] { "CFCrashingSlam", "CFDisarmingTwist", "CFTacticalReflexes" },
    };

    private static CFCharacterBuildData Fighter() => new()
    {
        Class = "Fighter",
        ClassChoices = { "FighterStrength", "FighterAthletics" },
        ClassTrainedSkills = { "Thievery", "Medicine", "Intimidation", "Survival" },
        SkillFeatLevel2 = "CFDirtyTrick",
    };

    [Test]
    public async Task EveryListedFeatIsSelectableAtItsLevelWithTheRightPrerequisites()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var all = prototypes.EnumeratePrototypes<CFFeatPrototype>().Where(f => f.FitsClass("Fighter", 10)).ToList();
            Assert.That(all.Select(f => f.ID), Is.EquivalentTo(Roster.Values.SelectMany(ids => ids)));

            bool Offered(CFCharacterBuildData build, int level, string id) =>
                CFLevelUp.FeatOptions(prototypes, build, "Human", CFLevelSlot.ClassFeat, level).Any(f => f.ID == id);

            foreach (var (level, ids) in Roster)
            {
                foreach (var id in ids)
                {
                    var feat = prototypes.Index<CFFeatPrototype>(id);
                    Assert.That(feat.Level, Is.EqualTo(level), id);
                    Assert.That(feat.PendingAction, Is.False, id);
                    Assert.That(feat.Grants, Is.Not.Empty, id);
                    var build = Fighter();
                    if (id == "CFPowerfulShove")
                        build.ClassFeatLevel2 = "CFAggressiveBlockFighter";
                    if (id == "CFCrashingSlam")
                        build.ClassFeatLevel4 = "CFSlamDown";

                    if (level > 1)
                        Assert.That(Offered(build, level - 1, id), Is.False, id);
                    Assert.That(Offered(build, level, id), Is.True, id);
                    if (level == 1)
                        build.ClassFeat = id;
                    else
                        CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, level, id);
                    Assert.That(CFSkills.SelectedFeats(prototypes, build, "Human", "Fighter", level).Count(f => f.ID == id),
                        Is.EqualTo(1), id);
                    if (level < 10)
                        Assert.That(Offered(build, level == 1 ? 2 : level + 2, id), Is.False, id);
                }
            }

            var untrained = Fighter();
            untrained.ClassChoices[1] = "FighterAcrobatics";
            untrained.SkillFeatLevel2 = null;
            var daily = CFOptionChoices.DailySlots(prototypes, untrained, "Human", 9).Single();
            var available = CFOptionChoices.Allowed(prototypes, daily.Choice, untrained, "Human", level: 9);
            foreach (var id in new[]
                     {
                         "CFSlamDown", "CFBarrelingChargeFighter", "CFDisarmingStance", "CFDisarmingTwist",
                         "CFPowerfulShove", "CFCheatersAlwaysProsper", "CFCrashingSlam",
                     })
            {
                Assert.That(Offered(untrained, 10, id), Is.False, id);
                Assert.That(available, Does.Not.Contain(id), id);
            }
        });
    }

    [Test]
    public async Task EachEligibleDailyFeatGivesExactlyItsOwnGrantsUntilReplaced()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(Fighter());
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, profile);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var build = xp.Build!;
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            var actions = SEntMan.System<SharedActionsSystem>();
            var daily = SEntMan.System<CFDailyChoiceSystem>();
            var rest = SEntMan.System<CFLongRestSystem>();
            SEntMan.GetComponent<CFCombatantComponent>(hero).Level = 9;
            features.ApplyClassFeatures(hero, prototypes.Index<CFClassPrototype>("Fighter"), 9);
            features.ApplyFeat(hero, prototypes.Index<CFFeatPrototype>("CFDirtyTrick"));
            var slot = CFOptionChoices.DailySlots(prototypes, build, "Human", 9).Single();
            var expected = Roster.Where(pair => pair.Key <= 8).SelectMany(pair => pair.Value)
                .Where(id => id != "CFPowerfulShove").ToList();
            Assert.That(CFOptionChoices.Allowed(prototypes, slot.Choice, build, "Human", level: 9),
                Is.EquivalentTo(expected));

            void Check(CFFeatPrototype feat, bool active)
            {
                Assert.That(features.HasFeat(hero, feat.ID), Is.False, feat.ID);
                foreach (var grant in feat.Grants)
                {
                    switch (grant)
                    {
                        case CFGrantAction action:
                            var count = actions.GetActions(hero).Count(a =>
                                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == action.Action.Id);
                            Assert.That(count, Is.EqualTo(active ? 1 : 0), feat.ID);
                            break;
                        case CFGrantOption { Option: { } option }:
                            Assert.That(Enabled(options, option), Is.EqualTo(active), feat.ID);
                            break;
                        default:
                            Assert.Fail($"Unverified daily grant on {feat.ID}");
                            break;
                    }
                }
            }

            CFFeatPrototype? previous = null;
            void Prepare(string id)
            {
                var feat = prototypes.Index<CFFeatPrototype>(id);
                Assert.That(daily.TrySetPlan(hero, new()
                {
                    new CFOptionPick { Source = slot.Source, Slot = slot.Slot, Value = id },
                }), Is.True, id);
                Check(feat, false);
                rest.LongRest(hero);
                Assert.That(xp.DailyFeat, Is.EqualTo(id));
                if (previous != null)
                    Check(previous, false);
                Check(feat, true);
                previous = feat;
            }

            foreach (var id in expected)
                Prepare(id);

            // This prerequisite must be permanent. The earlier prepared Brutish Shove cannot qualify.
            build.ClassFeatLevel2 = "CFBrutishShove";
            features.ApplyFeat(hero, prototypes.Index<CFFeatPrototype>("CFBrutishShove"));
            Prepare("CFPowerfulShove");
            Prepare("CFQuickShieldBlock");
            Assert.That(features.HasFeat(hero, "CFBrutishShove"), Is.True);
        });
    }

    private static bool Enabled(CFCombatOptionsComponent options, CFCombatOption option) => option switch
    {
        CFCombatOption.AggressiveBlock => options.AggressiveBlock,
        CFCombatOption.BladeBrake => options.BladeBrake,
        CFCombatOption.CheatersAlwaysProsper => options.CheatersAlwaysProsper,
        CFCombatOption.DoubleSlice => options.DoubleSlice,
        CFCombatOption.ExactingStrike => options.ExactingStrike,
        CFCombatOption.FreeStepWithShield => options.FreeStepWithShield,
        CFCombatOption.PowerfulShove => options.PowerfulShove,
        CFCombatOption.QuickShieldBlock => options.QuickShieldBlock,
        CFCombatOption.ReactiveShield => options.ReactiveShield,
        CFCombatOption.SnaggingStrike => options.SnaggingStrike,
        CFCombatOption.ViciousSwing => options.ViciousSwing,
        _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unverified daily option"),
    };
}
