using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFDiseaseTest : GameTest
{
    private static readonly ProtoId<CFHeritagePrototype> CreatedFleshwarpId = "CreatedFleshwarp";
    private static readonly ProtoId<CFAfflictionPrototype> VirulentDiseaseTestId = "CFVirulentDiseaseTest";
    private static readonly ProtoId<CFAfflictionPrototype> PutridPlagueId = "PutridPlague";
    private static readonly ProtoId<CFAfflictionPrototype> ViperVenomId = "ViperVenom";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: cfAffliction
  id: CFVirulentDiseaseTest
  dc: 20
  traits: [Disease, Virulent]
  onsetSeconds: 30
  exposureCooldownSeconds: 0
  stages:
  - seconds: 60
  - seconds: 60
  - seconds: 60
  - seconds: 60
";

    private EntityUid Hero(CFDevMap map, string heritage = null)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero).PrintedFortitude = -100;
        if (heritage != null)
        {
            var proto = Server.ProtoMan.Index<CFHeritagePrototype>(heritage);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, proto.Grants, $"heritage:{heritage}");
        }
        return hero;
    }

    [Test]
    public async Task RepeatedDiseaseExposureDoesNotWorsenTheOnsetOrAnActiveStage()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var uid = Hero(map);
            var system = SEntMan.System<CFAfflictionSystem>();
            system.Expose(uid, "CFVirulentDiseaseTest");
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(uid).Active.Single();
            var pending = active.PendingStage;
            system.Expose(uid, "CFVirulentDiseaseTest");
            Assert.That(active.PendingStage, Is.EqualTo(pending));
            active.Stage = 1;
            active.RecoveryStarted = true;
            system.Expose(uid, "CFVirulentDiseaseTest");
            Assert.That(active.Stage, Is.EqualTo(1));
            Assert.That(active.RecoveryStarted);
        });
    }

    [Test]
    public async Task CreatedFleshwarpHasNoHungerAndResistsDiseaseOnly()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var uid = Hero(map);
            var needs = SEntMan.GetComponent<SatiationComponent>(uid);
            Assert.That(needs.Has(SatiationSystem.Hunger));
            Assert.That(needs.Has(SatiationSystem.Thirst));
            var heritage = Server.ProtoMan.Index(CreatedFleshwarpId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(uid, heritage.Grants, heritage.ID);
            Assert.That(needs.Has(SatiationSystem.Hunger), Is.False);
            Assert.That(needs.Has(SatiationSystem.Thirst));
            var conditions = SEntMan.System<CFConditionSystem>();
            var normal = conditions.DefenseModifier(uid, CFDefenseType.Fortitude);
            Assert.That(conditions.DefenseModifier(uid, CFDefenseType.Fortitude, new() { "Disease" }), Is.EqualTo(normal + 2));
            Assert.That(conditions.DefenseModifier(uid, CFDefenseType.Fortitude, new() { "Poison" }), Is.EqualTo(normal));
        });
    }

    [Test]
    public async Task IrongutOnlyImprovesIngestedSavesAndRetchKeepsTheOriginalCause()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var uid = Hero(map, "IrongutGoblin");
            var conditions = SEntMan.System<CFConditionSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            var normal = conditions.DefenseModifier(uid, CFDefenseType.Fortitude);
            var args = new CFEffectArgs { User = uid, Target = uid, Source = uid, Dc = 16, Traits = new() { "Ingested", "Poison" } };
            Assert.That(conditions.DefenseModifier(uid, CFDefenseType.Fortitude, args.Traits), Is.EqualTo(normal + 2));
            Assert.That(conditions.DefenseModifier(uid, CFDefenseType.Fortitude, new() { "Poison" }), Is.EqualTo(normal));
            Assert.That(bonuses.UpgradeSave(uid, CFDefenseType.Fortitude, CFDegree.Success, args.Traits), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(bonuses.UpgradeSave(uid, CFDefenseType.Will, CFDegree.Success, args.Traits), Is.EqualTo(CFDegree.Success));
            var effect = new CFApplyConditionEffect { Condition = CFConditionKind.Sickened };
            effect.Apply(SEntMan, args);
            args.Traits.Clear();
            effect.Apply(SEntMan, args);
            var sicknesses = SEntMan.GetComponent<CFConditionComponent>(uid).Sicknesses!;
            Assert.That(sicknesses.Count, Is.EqualTo(2));
            Assert.That(sicknesses[0].Traits.Contains("Ingested"));
            Assert.That(sicknesses[1].Traits.Contains("Ingested"), Is.False);
        });
    }

    [Test]
    public async Task SewerRatResistsPlagueSpecifically()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<CFAfflictionSystem>();
            var uid = Hero(map, "SewerRat");
            system.Expose(uid, "PutridPlague");
            Assert.That(system.Stage(uid, "PutridPlague"), Is.Null);
            system.Expose(uid, "CFVirulentDiseaseTest");
            Assert.That(system.Stage(uid, "CFVirulentDiseaseTest"), Is.Zero);
            var other = Hero(map);
            system.Expose(other, "PutridPlague");
            Assert.That(system.Stage(other, "PutridPlague"), Is.Zero);
        });
    }

    [Test]
    public async Task VirulentRecoveryNeedsPairsOfSavesAndLosesProgressOnFailure()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan.Index(VirulentDiseaseTestId);
            var active = new CFActiveAffliction { Id = proto.ID };
            int Save(CFDegree degree) => CFAfflictionSystem.StageChange(active, proto, degree, 0);

            Assert.That(Save(CFDegree.Success), Is.Zero);
            Assert.That(Save(CFDegree.Failure), Is.EqualTo(1));
            Assert.That(Save(CFDegree.Success), Is.Zero);
            Assert.That(Save(CFDegree.Success), Is.EqualTo(-1));
            Assert.That(Save(CFDegree.Success), Is.Zero);
            Assert.That(Save(CFDegree.CriticalSuccess), Is.EqualTo(-1));
            Assert.That(Save(CFDegree.Success), Is.Zero);
            Assert.That(Save(CFDegree.CriticalFailure), Is.EqualTo(2));
            Assert.That(active.RecoveryStarted, Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task PlagueSymptomsFollowTheDiseaseWithoutErasingOtherSources(bool overlap)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid uid = default;
        await Server.WaitAssertion(() =>
        {
            uid = Hero(map);
            var disease = SEntMan.System<CFAfflictionSystem>();
            disease.Expose(uid, "PutridPlague");
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(uid).Active.Single();
            active.PendingStage = 3;
            active.NextTick = TimeSpan.Zero;
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var cond = SEntMan.GetComponent<CFConditionComponent>(uid);
            Assert.That(cond.SickenedValue, Is.EqualTo(1));
            Assert.That(cond.RetchAction, Is.Null);
            Assert.That(conditions.Value(uid, CFConditionKind.Slowed), Is.EqualTo(1));
            Assert.That(cond.ValueUntil.ContainsKey(CFConditionKind.Slowed), Is.False);
            conditions.EndCondition(uid, CFConditionKind.Sickened);
            Assert.That(cond.SickenedValue, Is.EqualTo(1));

            if (overlap)
            {
                conditions.ApplyCondition(uid, CFConditionKind.Sickened, 2, 60f, uid, 20);
                conditions.ApplyCondition(uid, CFConditionKind.Slowed, 2, 60f, uid, 20);
            }
            else
            {
                conditions.ApplyCondition(uid, CFConditionKind.Slowed, 2, 1f, uid, 20);
                cond.ValueUntil[CFConditionKind.Slowed] = TimeSpan.Zero;
            }
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.Value(uid, CFConditionKind.Slowed), Is.EqualTo(overlap ? 2 : 1));
            SEntMan.GetComponent<CFCombatantComponent>(uid).PrintedFortitude = 100;
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(uid).Active.Single();
            active.NextTick = TimeSpan.Zero;
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var disease = SEntMan.System<CFAfflictionSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var cond = SEntMan.GetComponent<CFConditionComponent>(uid);
            Assert.That(disease.Stage(uid, "PutridPlague"), Is.InRange(1, 2));
            Assert.That(cond.SickenedValue, Is.EqualTo(overlap ? 2 : 1));
            Assert.That(conditions.Value(uid, CFConditionKind.Slowed), Is.EqualTo(overlap ? 2 : 0));
            Assert.That(disease.Cure(uid, CFConditionKind.Diseased), Is.EqualTo(1));
            Assert.That(cond.SickenedValue, Is.EqualTo(overlap ? 2 : 0));
            Assert.That(conditions.Value(uid, CFConditionKind.Slowed), Is.EqualTo(overlap ? 2 : 0));
            Assert.That(conditions.Has(uid, CFConditionKind.Diseased), Is.False);
        });
    }

    [Test]
    public async Task OrdinaryRecoveryAndStrongBloodedBonusAreUnchanged()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan.Index(PutridPlagueId);
            var active = new CFActiveAffliction { Id = proto.ID };
            Assert.That(CFAfflictionSystem.StageChange(active, proto, CFDegree.Success, 0), Is.EqualTo(-1));
            Assert.That(CFAfflictionSystem.StageChange(active, proto, CFDegree.CriticalSuccess, 0), Is.EqualTo(-2));
            var poison = Server.ProtoMan.Index(ViperVenomId);
            Assert.That(CFAfflictionSystem.StageChange(active, poison, CFDegree.Success, 1), Is.EqualTo(-2));
            Assert.That(CFAfflictionSystem.StageChange(active, poison, CFDegree.CriticalSuccess, 1), Is.EqualTo(-3));
        });
    }
}
