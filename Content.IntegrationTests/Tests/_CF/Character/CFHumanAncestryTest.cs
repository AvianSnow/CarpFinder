using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Server.CF.Actions;
using Content.Server.CF.Character;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Spells;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFHumanAncestryTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFHumanAncestryHero
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFParty
    party: Adventurers
";

    private EntityUid Hero(CFDevMap map, CFCharacterBuildData build, int x = 0)
    {
        var hero = SEntMan.SpawnAttachedTo("CFHumanAncestryHero", map.Local(x, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
        return hero;
    }

    private CFFeatPrototype Feat(string id) => Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(id));

    private void Advance(EntityUid hero, int levels)
    {
        SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, levels * CFExperienceComponent.XpPerLevel);
    }

    [Test]
    public async Task SkilledHumanMatchesBuilderAndFreshProgression()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Fighter",
                Heritage = "SkilledHuman",
                OptionPicks = new() { new CFOptionPick { Source = "SkilledHuman", Value = "Occultism" } },
            };
            var hero = Hero(map, build);
            Advance(hero, 3);
            var stats = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, stats, "Occultism"), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFLevelUp.SkillOptions(Server.ProtoMan, build, "Human", 5).Exists(s => s.ID == "Occultism"), Is.False);
            Advance(hero, 1);
            var fresh = Hero(map, build, 1);
            Advance(fresh, 4);
            Assert.That(CFSkills.BuildRank(Server.ProtoMan, build, "Human", "Occultism", 5), Is.EqualTo(CFProficiencyRank.Expert));
            foreach (var actor in new[] { hero, fresh })
            {
                var combat = SEntMan.GetComponent<CFCombatantComponent>(actor);
                Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Occultism"), Is.EqualTo(CFProficiencyRank.Expert));
                Assert.That(combat.SkillIncreases, Is.EquivalentTo(new[] { "Occultism" }));
            }

            build.SkillIncreaseLevel3 = "Occultism";
            var early = Hero(map, build, 2);
            Advance(early, 6);
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, SEntMan.GetComponent<CFCombatantComponent>(early), "Occultism"),
                Is.EqualTo(CFProficiencyRank.Expert));
        });
    }

    [Test]
    public async Task AidControlAndAllyDetectionUseTheCorrectActor()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var helper = Hero(map, new CFCharacterBuildData { Class = "Fighter", AncestryFeat = "CFCooperativeNature" });
            var ally = Hero(map, new CFCharacterBuildData { Class = "Fighter", AncestryFeat = "CFHaughtyObstinacy" }, 1);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(SEntMan.System<CFManeuverSystem>().AidModifier(helper), Is.EqualTo(conditions.PerceptionModifier(helper) + 4));
            Assert.That(conditions.MentalControlResult(ally, CFDegree.Success), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(conditions.MentalControlResult(helper, CFDegree.Success), Is.EqualTo(CFDegree.Success));
            Assert.That(SEntMan.System<CFNpcAttitudeSystem>().CoercionResult(helper, ally, CFDegree.Failure),
                Is.EqualTo(CFDegree.CriticalFailure));
            var stealth = SEntMan.EnsureComponent<CFStealthComponent>(ally);
            stealth.Active = true;
            stealth.Detection[helper] = CFDetection.Undetected;
            var senses = SEntMan.System<CFStealthSystem>();
            Assert.That(senses.Detection(ally, helper), Is.EqualTo(CFDetection.Undetected));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(helper, Feat("CFSenseAllies"));
            Assert.That(senses.Detection(ally, helper), Is.EqualTo(CFDetection.Hidden));
            Assert.That(conditions.TargetingDc(helper, ally), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task UnconventionalWeaponryAndImprovisationDoNotChangePermanentTraining()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Wizard",
                AncestryFeat = "CFUnconventionalWeaponry",
                OptionPicks = new() { new CFOptionPick { Source = "CFUnconventionalWeaponry", Value = "pick:CFDogslicer" } },
            };
            var hero = Hero(map, build);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(combat.UnconventionalWeapon?.Id, Is.EqualTo("CFDogslicer"));
            build.OptionPicks[0].Value = "pick:CFDwarvenWarAxe";
            Assert.That(CFOptionChoices.Valid(Server.ProtoMan, build, "Human"), Is.Empty);
            build.Class = "Fighter";
            Assert.That(CFOptionChoices.Valid(Server.ProtoMan, build, "Human"), Has.Count.EqualTo(1));
            combat.Level = 5;
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            features.ApplyFeat(hero, Feat("CFUntrainedImprovisation"));
            Assert.That(CFDefense.Improvisation(combat), Is.EqualTo(4));
            Assert.That(CFDefense.CanAttemptTrainedAction(Server.ProtoMan, combat, "Thievery"), Is.False);
            features.ApplyFeat(hero, Feat("CFCleverImproviser"));
            Assert.That(CFDefense.CanAttemptTrainedAction(Server.ProtoMan, combat, "Thievery"));
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Thievery"), Is.EqualTo(CFProficiencyRank.Untrained));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithCFBuild(new CFCharacterBuildData()));
            Assert.That(combat.CleverImproviser, Is.False);
            Assert.That(combat.UntrainedImprovisation, Is.False);
        });
    }

    [Test]
    public async Task AdaptedMagicUsesTheClassBookAndCannotHeighten()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData
            {
                Class = "Wizard",
                AncestryFeat = "CFAdaptedCantrip",
                AncestryFeatLevel5 = "CFAdaptiveAdept",
                OptionPicks = new()
                {
                    new CFOptionPick { Source = "CFAdaptedCantrip", Value = "Guidance" },
                    new CFOptionPick { Source = "CFAdaptiveAdept", Value = "Heal" },
                },
            };
            var wizard = Server.ProtoMan.Index(new ProtoId<CFClassPrototype>("Wizard"));
            var count = wizard.Spellcasting!.Cantrips;
            Assert.That(CFSpellSlots.ForClass(wizard, build: build)[0].Count, Is.EqualTo(count - 1));
            build.Spells.Add(new CFSpellPick { Rank = 0, Index = count - 1, Spell = "Ignition" });
            Assert.That(CFSpellSlots.Allowed(Server.ProtoMan, build), Is.Empty);
            Assert.That(CFOptionChoices.Valid(Server.ProtoMan, build, "Human"), Has.Count.EqualTo(2));
            var hero = Hero(map, build);
            Advance(hero, 4);
            var book = SEntMan.GetComponent<CFSpellbookComponent>(hero).Entries[0];
            Assert.That(book.AdaptedSpell?.Id, Is.EqualTo("Heal"));
            Assert.That(CFPreparedSpells.IsValidPlan(book, new() { new CFPreparedSlot("Heal", 1) }));
            Assert.That(CFPreparedSpells.IsValidPlan(book, new() { new CFPreparedSlot("Heal", 2) }), Is.False);
            int GuidanceCount() => SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .Count(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "CFGuidance");
            Assert.That(GuidanceCount(), Is.EqualTo(1));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var human = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            spawn.ApplyBuild(hero, human.WithCFBuild(build.Clone()));
            Assert.That(GuidanceCount(), Is.EqualTo(1));
            spawn.ApplyBuild(hero, human.WithCFBuild(new CFCharacterBuildData { Class = "Wizard" }));
            Assert.That(GuidanceCount(), Is.Zero);
            build.OptionPicks[1].Value = "Guidance";
            Assert.That(CFOptionChoices.Valid(Server.ProtoMan, build, "Human"), Has.Count.EqualTo(1));
            build.Class = "Fighter";
            Assert.That(CFOptionChoices.Valid(Server.ProtoMan, build, "Human"), Is.Empty);
        });
    }
}
