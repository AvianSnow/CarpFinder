using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.Rest;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFDailyChoiceSystem))]
public sealed class CFCombatFlexibilityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static CFCharacterBuildData Fighter() => new()
    {
        Class = "Fighter",
        ClassChoices = { "FighterStrength", "FighterAthletics" },
        ClassFeat = "CFViciousSwing",
    };

    [Test]
    public async Task OnlyAnUnownedQualifyingFighterFeatCanBePrepared()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var build = Fighter();
            var slot = CFOptionChoices.DailySlots(prototypes, build, "Human", 9).Single();
            CFOptionPick Pick(string value) => new() { Source = slot.Source, Slot = slot.Slot, Value = value };
            bool Allowed(string value, int level = 9) =>
                CFOptionChoices.IsValidDailyPlan(prototypes, build, "Human", level, new[] { Pick(value) });

            Assert.That(Allowed("CFQuickShieldBlock", 8), Is.False);
            Assert.That(Allowed("CFQuickShieldBlock"), Is.True);
            Assert.That(Allowed("CFViciousSwing"), Is.False);
            Assert.That(Allowed("CFTacticalReflexes", 10), Is.False);
            Assert.That(Allowed("CFPowerfulShove"), Is.False);
            Assert.That(Allowed("CFSteadyBalance"), Is.False);
            Assert.That(Allowed("unknown"), Is.False);
            Assert.That(CFOptionChoices.IsValidDailyPlan(prototypes, build, "Human", 9,
                new[] { Pick("CFDoubleSlice"), Pick("CFQuickShieldBlock") }), Is.False);
            Assert.That(CFLevelUp.NewOptionSlots(prototypes, build, "Human", 9).Any(s => s.Source == slot.Source), Is.False);

            // A forged permanent pick must never qualify the build for Crashing Slam.
            build.OptionPicks.Add(Pick("CFSlamDown"));
            Assert.That(CFOptionChoices.Valid(prototypes, build, "Human"), Is.Empty);
            Assert.That(CFSkills.Qualifies(prototypes, build, "Human", prototypes.Index<CFFeatPrototype>("CFCrashingSlam"), 10), Is.False);
            build.ClassChoices.Clear();
            build.ClassChoices.Add("FighterAcrobatics");
            Assert.That(Allowed("CFSlamDown"), Is.False);
            build.Class = "Wizard";
            Assert.That(Allowed("CFDoubleSlice"), Is.False);
        });
    }

    [Test]
    public async Task WeaponFeatsUseTheSameEligibilityForPermanentAndDailyChoices()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ProtoMan;
            var build = Fighter();
            var slot = CFOptionChoices.DailySlots(prototypes, build, "Human", 9).Single();
            var daily = CFOptionChoices.Allowed(prototypes, slot.Choice, build, "Human", level: 9);
            var permanent = CFLevelUp.FeatOptions(prototypes, build, "Human", CFLevelSlot.ClassFeat, 4)
                .Select(feat => feat.ID).ToList();
            foreach (var id in new[] { "CFAssistingShot", "CFHaftStrikerStanceFighter", "CFSleekReposition" })
            {
                Assert.That(permanent, Does.Contain(id));
                Assert.That(daily, Does.Contain(id));
                build.ClassFeatLevel4 = id;
                Assert.That(CFOptionChoices.Allowed(prototypes, slot.Choice, build, "Human", level: 9), Does.Not.Contain(id));
            }

            Assert.That(daily, Does.Not.Contain("CFHaftStrikerStanceRanger"));
            Assert.That(daily, Does.Not.Contain("CFHaftStrikerStanceRogue"));
        });
    }

    [Test]
    public async Task ReplacingPreparedStanceAlsoRetiresItsSecondaryStrike()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(Fighter());
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, profile);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            SEntMan.GetComponent<CFCombatantComponent>(hero).Level = 9;
            var slot = CFOptionChoices.DailySlots(Server.ProtoMan, xp.Build!, "Human", 9).Single();
            var actions = SEntMan.System<SharedActionsSystem>();
            void Prepare(string id)
            {
                Assert.That(SEntMan.System<CFDailyChoiceSystem>().TrySetPlan(hero, new()
                {
                    new CFOptionPick { Source = slot.Source, Slot = slot.Slot, Value = id },
                }));
                SEntMan.System<CFLongRestSystem>().LongRest(hero);
            }

            Prepare("CFHaftStrikerStanceFighter");
            var spear = SEntMan.SpawnAttachedTo("CFLongspear", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, spear));
            var wield = SEntMan.GetComponent<WieldableComponent>(spear);
            Assert.That(wield.Wielded || SEntMan.System<SharedWieldableSystem>().TryWield((spear, wield), hero));
            var stance = actions.GetActions(hero).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActHaftStrikerStance");
            actions.PerformAction(hero, stance, new CFActivityInstantEvent());
            var active = SEntMan.GetComponent<CFActiveStanceComponent>(hero);
            Assert.That(active.HaftStrike, Is.Not.Null);
            Prepare("CFAssistingShot");
            Assert.That(active.Stance, Is.Null);
            Assert.That(active.HaftStrike, Is.Null);
            var known = actions.GetActions(hero).Select(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID).ToList();
            Assert.That(known, Does.Not.Contain("CFActHaftStrike"));
            Assert.That(known, Does.Not.Contain("CFActHaftStrikerStance"));
            Assert.That(known, Does.Contain("CFActAssistingShot"));
        });
    }

    [Test]
    public async Task RestSwapsTemporaryGrantsAndRebuildRemovesThem()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var prototypes = Server.ProtoMan;
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            spawn.ApplyBuild(hero, human.WithCFBuild(Fighter()));
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var rest = SEntMan.System<CFLongRestSystem>();
            var daily = SEntMan.System<CFDailyChoiceSystem>();
            combat.Level = 9;
            features.ApplyClassFeatures(hero, prototypes.Index<CFClassPrototype>("Fighter"), 9);
            var slot = CFOptionChoices.DailySlots(prototypes, xp.Build!, "Human", 9).Single();
            bool Plan(string id) => daily.TrySetPlan(hero, new()
            {
                new CFOptionPick { Source = slot.Source, Slot = slot.Slot, Value = id },
            });
            int Slams() => SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .Count(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "CFActSlamDown");

            Assert.That(Plan("CFSlamDown"), Is.True);
            Assert.That(Plan("CFTacticalReflexes"), Is.False);
            Assert.That(Slams(), Is.Zero);
            rest.LongRest(hero);
            rest.LongRest(hero);
            Assert.That(Slams(), Is.EqualTo(1));
            Assert.That(xp.DailyFeat, Is.EqualTo("CFSlamDown"));
            Assert.That(CFSkills.Qualifies(prototypes, xp.Build!, "Human", prototypes.Index<CFFeatPrototype>("CFCrashingSlam"), 10), Is.False);

            Assert.That(Plan("CFDoubleSlice"), Is.True);
            Assert.That(Slams(), Is.EqualTo(1));
            rest.LongRest(hero);
            Assert.That(Slams(), Is.Zero);
            Assert.That(options.DoubleSlice, Is.True);
            Assert.That(Plan("CFExactingStrike"), Is.True);
            rest.LongRest(hero);
            Assert.That(options.DoubleSlice, Is.False);
            Assert.That(options.ExactingStrike, Is.True);

            features.SetOption(hero, CFCombatOption.ExactingStrike, "external");
            Assert.That(Plan("CFSlamDown"), Is.True);
            rest.LongRest(hero);
            Assert.That(options.ExactingStrike, Is.True);
            Assert.That(Slams(), Is.EqualTo(1));

            // A later permanent choice shares the action. The stale plan expires without deleting that action.
            xp.Build!.ClassFeatLevel4 = "CFSlamDown";
            features.ApplyFeat(hero, prototypes.Index<CFFeatPrototype>("CFSlamDown"));
            rest.LongRest(hero);
            Assert.That(xp.DailyFeat, Is.Null);
            Assert.That(xp.DailyPlan, Is.Empty);
            Assert.That(Slams(), Is.EqualTo(1));
            Assert.That(Plan("CFQuickShieldBlock"), Is.True);
            rest.LongRest(hero);
            Assert.That(options.QuickShieldBlock, Is.True);
            spawn.ApplyBuild(hero, human.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(options.QuickShieldBlock, Is.False);
            Assert.That(options.ExactingStrike, Is.True);
            Assert.That(xp.DailyFeat, Is.Null);
            Assert.That(xp.DailyPlan, Is.Empty);
        });
    }
}
