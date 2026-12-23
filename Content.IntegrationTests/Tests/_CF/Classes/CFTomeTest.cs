using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Classes;

[TestFixture]
[TestOf(typeof(CFTomeSystem))]
public sealed class CFTomeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Tome = "ImplementTome";
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private static CFOptionPick Pick(int slot, string skill)
    {
        return new CFOptionPick { Source = Tome, Slot = slot, Value = skill };
    }

    [Test]
    public async Task SecondTomeGetsTwoDailyPicksOnlyAtFive()
    {
        await Server.WaitAssertion(() =>
        {
            var build = new CFCharacterBuildData { Class = "Thaumaturge" };
            build.ClassChoices.Add("ImplementAmulet");
            build.ClassChoices.Add("SecondImplementTome");
            var choices = CFOptionChoices.DailySlots(Server.ProtoMan, build, null, 5);
            Assert.That(choices.Count, Is.EqualTo(2));
            Assert.That(choices.All(c => c.Source == "SecondImplementTome"));
            Assert.That(CFOptionChoices.DailySlots(Server.ProtoMan, build, null, 4), Is.Empty);
            build.ClassChoices.Clear();
            build.ClassChoices.Add(Tome);
            build.ClassChoices.Add("SecondImplementTome");
            Assert.That(CFClassChoices.Selected(Server.ProtoMan, build).Count, Is.EqualTo(1));
            Assert.That(CFOptionChoices.DailySlots(Server.ProtoMan, build, null, 7).Count, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task TomeSkillsChangeWithPreparationLevelAndPossession()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        EntityUid hero = default, tome = default;
        CFCombatantComponent combat = default!;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            combat = SEntMan.EnsureComponent<CFCombatantComponent>(hero);
            combat.Level = 1;
            combat.ClassId = "Thaumaturge";
            var build = new CFCharacterBuildData { Class = "Thaumaturge" };
            build.ClassChoices.Add(Tome);
            build.OptionPicks.Add(Pick(0, "Athletics"));
            build.OptionPicks.Add(Pick(1, "Stealth"));
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(hero);
            xp.Build = build;
            xp.OptionPicks = CFOptionChoices.Valid(Server.ProtoMan, build, null);
            Assert.That(xp.OptionPicks.Count, Is.EqualTo(2));
            Assert.That(CFOptionChoices.TrainedSkills(Server.ProtoMan, build, null, 1), Is.Empty);
            SEntMan.EnsureComponent<CFTomeTrainingComponent>(hero);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyOptionPicks(hero, Tome);
            tome = SEntMan.SpawnAttachedTo("CFImplementTome", map.Local(0, 0));
            Assert.That(Hands.TryPickupAnyHand(hero, tome));
        });

        foreach (var (level, first, second) in new[]
        {
            (1, CFProficiencyRank.Trained, CFProficiencyRank.Trained),
            (3, CFProficiencyRank.Expert, CFProficiencyRank.Trained),
            (5, CFProficiencyRank.Expert, CFProficiencyRank.Expert),
            (7, CFProficiencyRank.Master, CFProficiencyRank.Expert),
            (9, CFProficiencyRank.Master, CFProficiencyRank.Master),
        })
        {
            await Server.WaitPost(() =>
            {
                combat.Level = level;
                if (level == 7)
                    SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero).AdeptImplement = CFImplementKind.Tome;
            });
            await Pair.RunSeconds(0.35f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Athletics"), Is.EqualTo(first));
                Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Stealth"), Is.EqualTo(second));
                Assert.That(CFDefense.PermanentSkillRank(Server.ProtoMan, combat, "Athletics"),
                    Is.EqualTo(CFProficiencyRank.Untrained));
            });
        }

        await Server.WaitAssertion(() =>
        {
            var daily = SEntMan.System<CFDailyChoiceSystem>();
            Assert.That(daily.TrySetPlan(hero, new() { Pick(0, "Stealth") }), Is.False);
            Assert.That(daily.TrySetPlan(hero, new() { Pick(0, "Survival") }));
            daily.Apply(hero);
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Athletics"), Is.EqualTo(CFProficiencyRank.Untrained));
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Survival"), Is.EqualTo(CFProficiencyRank.Master));
            Assert.That(Hands.TryDrop(hero, tome, checkActionBlocker: false));
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(combat.TemporarySkills.Any(s => s.FromTome), Is.False);
            Assert.That(Hands.TryPickupAnyHand(hero, tome));
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Survival"), Is.EqualTo(CFProficiencyRank.Master)));
    }

    [Test]
    public async Task AdeptRecallAndInsightAreBothLimitedToOnePerTurn()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            var tome = SEntMan.SpawnAttachedTo("CFImplementTome", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero).AdeptImplement = CFImplementKind.Tome;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
            SEntMan.EnsureComponent<CFCombatantComponent>(hero).PrintedSkills["Arcana"] = 60;
            SEntMan.EnsureComponent<CFTomeTrainingComponent>(hero);
            var tomes = SEntMan.System<CFTomeSystem>();
            Assert.That(tomes.TryRecall(hero), Is.False);
            Assert.That(Hands.TryPickupAnyHand(hero, tome));
            var recall = SEntMan.System<CFManeuverSystem>();
            Assert.That(recall.TryRecall(hero, foe)?.IsSuccess(), Is.True);
            Assert.That(tomes.TryRecall(hero), Is.False);
            Assert.That(tomes.TakeInsight(hero, hero), Is.False);
            Assert.That(tomes.TakeInsight(hero, foe));
            Assert.That(tomes.TakeInsight(hero, foe), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = 0f;
            Assert.That(recall.CanUse(hero, CFBasicAction.RecallKnowledge, foe));
            Assert.That(recall.TryUse(hero, CFBasicAction.RecallKnowledge, foe));
            Assert.That(pool.Stamina, Is.Zero);
            Assert.That(recall.CanUse(hero, CFBasicAction.RecallKnowledge, foe), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
            Assert.That(tomes.TakeInsight(hero, foe), Is.False);
        });
    }
}
