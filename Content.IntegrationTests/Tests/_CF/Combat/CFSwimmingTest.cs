using System;
using System.Numerics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.IntegrationTests.Fixtures;
using Content.Server.Body.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.StatusEffectNew;
using Content.Shared.CF.Checks;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Terrain;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFWaterSystem))]
public sealed class CFSwimmingTest : GameTest
{
    private static readonly ProtoId<CFFeatPrototype> StudentofWaterId = "CFStudentofWater";
    private static readonly ProtoId<CFFeatPrototype> MarinersFireId = "CFMarinersFire";
    private static readonly ProtoId<CFFeatPrototype> AquaticElfWarriorId = "CFAquaticElfWarrior";
    private static readonly ProtoId<CFFeatPrototype> UnderwaterMarauderId = "CFUnderwaterMarauder";

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;
    private CFTerrainSystem Terrain => SEntMan.System<CFTerrainSystem>();

    private EntityUid Swimmer()
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero);
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
        return hero;
    }

    private void Water(int x, int y) => SEntMan.SpawnAttachedTo("FloorWaterEntity", _map.Local(x, y));

    private CFTerrainWalkerComponent Check(EntityUid hero)
    {
        Terrain.Recheck(hero);
        return SEntMan.GetComponent<CFTerrainWalkerComponent>(hero);
    }

    private void Heritage(EntityUid hero, string id)
    {
        var heritage = Server.ProtoMan.Index<CFHeritagePrototype>(id);
        SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, heritage.Grants, $"heritage:{id}");
    }

    [Test]
    public async Task CalmWaterSlowsOnceAndBridgesRestoreDrySpeed()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            Water(0, 0);
            hero = Swimmer();
            Terrain.Recheck(hero);
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(15f / 25f).Within(0.01f));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsOffGuardTo(hero, hero));
            Heritage(hero, "SeaweedLeshy");
            Assert.That(conditions.IsOffGuardTo(hero, hero), Is.False);
            Assert.That(Check(hero).SwimFeet, Is.EqualTo(20));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(0.8f).Within(0.01f));
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Dry));
            Assert.That(movement.SprintSpeedModifier, Is.EqualTo(1f).Within(0.01f));
        });
    }

    [TestCase("WetlanderLizardfolk", "CFSwiftSwimmer", 25, false)]
    [TestCase("RiversideTripkee", "CFWaterweaveTripkee", 20, true)]
    [TestCase("TunnelfloodKobold", null, 15, false)]
    [TestCase("WavediverTengu", null, 15, false)]
    public async Task SwimmingGrantsUseTheMatchingHeritage(string heritage, string feat, int feet, bool breathes)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            SEntMan.EnsureComponent<CFExperienceComponent>(hero).Build = new CFCharacterBuildData { Heritage = heritage };
            Heritage(hero, heritage);
            if (feat != null)
            {
                var grants = Server.ProtoMan.Index<CFFeatPrototype>(feat).Grants;
                SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, grants, $"feat:{feat}");
            }

            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(walker.SwimFeet, Is.EqualTo(feet));
            Assert.That(walker.WaterBreathing, Is.EqualTo(breathes));
            Assert.That(walker.Multiplier, Is.EqualTo(feet / 25f).Within(0.01f));
        });
    }

    [Test]
    public async Task RapidsPushOnFailureOnlyOncePerRoundAndBridgesStopTheCheck()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var tile = SEntMan.SpawnAttachedTo("CFWaterRapids", _map.Local(0, 0));
            var flow = SEntMan.GetComponent<CFWaterTileComponent>(tile);
            Assert.That(flow.SwimDc, Is.EqualTo(20));
            Assert.That(flow.CurrentFeet, Is.EqualTo(10));
            var hero = Swimmer();
            var body = SEntMan.GetComponent<PhysicsComponent>(hero);
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.SkillChecks, CFBonusType.Untyped, -100, 60f);
            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(walker.Multiplier, Is.Zero);
            Assert.That(walker.SwimResult, Is.AnyOf(CFDegree.Failure, CFDegree.CriticalFailure));
            Assert.That(body.LinearVelocity.Length(), Is.Positive);
            var next = walker.NextSwimCheck;
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(hero, Vector2.Zero, body: body);
            Check(hero);
            Assert.That(body.LinearVelocity.Length(), Is.Zero);
            Assert.That(walker.NextSwimCheck, Is.EqualTo(next));
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Dry));
            Assert.That(walker.Multiplier, Is.EqualTo(1f));
            Assert.That(walker.SwimResult, Is.Null);
        });
    }

    [Test]
    public async Task SwiftSwimmersAndRainfallOrcsUseTheBestBonus()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            SEntMan.SpawnAttachedTo("CFWaterRiver", _map.Local(0, 0));
            var hero = Swimmer();
            var water = SEntMan.System<CFWaterSystem>();
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.SkillChecks, CFBonusType.Untyped, 100, 60f);
            Heritage(hero, "RainfallOrc");
            var walker = Check(hero);
            Assert.That(water.SwimBonus(hero, walker), Is.EqualTo(2));
            Assert.That(walker.SwimResult, Is.AnyOf(CFDegree.Success, CFDegree.CriticalSuccess));
            Assert.That(walker.Multiplier, Is.Positive);
            walker.SwimFeet = 30;
            Assert.That(water.SwimBonus(hero, walker), Is.EqualTo(4));
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.SkillChecks, CFBonusType.Circumstance, 1, 60f);
            Assert.That(water.SwimBonus(hero, walker), Is.EqualTo(3));
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.Success), Is.EqualTo(CFDegree.Success));
            Heritage(hero, "RiverAzarketi");
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.Success), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.Failure), Is.EqualTo(CFDegree.Failure));
            walker.SwimResult = CFDegree.CriticalSuccess;
            Assert.That(CFWaterSystem.MovementMultiplier(walker, 20), Is.EqualTo(35f / 20f));
        });
    }

    [Test]
    public async Task MurkeyedTargetsConcealedAndHiddenCreaturesMoreEasily()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Swimmer();
            var other = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyConcealed(other, 5, false, 60f);
            Assert.That(conditions.TargetingDc(hero, other), Is.EqualTo(5));
            Heritage(hero, "MurkeyedAzarketi");
            Assert.That(conditions.TargetingDc(hero, other), Is.EqualTo(3));
            conditions.ApplyConcealed(other, 11, true, 60f);
            Assert.That(conditions.TargetingDc(hero, other), Is.EqualTo(9));
        });
    }

    [Test]
    public async Task SwanDiveSwimBenefitsExpireAndOnlyProtectOneLanding()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            var water = SEntMan.System<CFWaterSystem>();
            var walker = Check(hero);
            var regular = walker.Multiplier;
            Assert.That(regular, Is.LessThan(1f));
            water.BeginDive(hero);
            Assert.That(water.LandDive(hero, impact: false));
            Assert.That(water.LandDive(hero, impact: true), Is.False);
            Assert.That(walker.Multiplier, Is.EqualTo(1f));
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.Success, true), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.CriticalFailure, true), Is.EqualTo(CFDegree.Failure));
            Assert.That(CFWaterSystem.SwimDegree(walker, CFDegree.Failure, true), Is.EqualTo(CFDegree.Failure));
            walker.DiveTiles = 0;
            Assert.That(Check(hero).Multiplier, Is.EqualTo(regular));
            walker.DiveTiles = 5;
            walker.DiveSwimUntil = default;
            Assert.That(Check(hero).Multiplier, Is.EqualTo(regular));
        });
    }

    [Test]
    public void WaterSprintRequiresStraightRunUpAndEndsWithoutMomentum()
    {
        var grid = new EntityUid(1);
        var run = new CFWaterRun();
        bool Walk(float x, float y, bool water) => run.Advance(grid, new Vector2(x, y), water, 6f);

        Assert.That(Walk(0, 0, false), Is.False);
        Walk(1, 0, false);
        Assert.That(Walk(2, 0, true), Is.False, "short run");
        Walk(3, 0, false);
        Walk(4, 0, false);
        Walk(5, 0, false);
        Assert.That(Walk(6, 0, true));
        Assert.That(Walk(7, 0, true));
        Assert.That(Walk(8, 0, true));
        Assert.That(Walk(9, 0, true), Is.False, "spent the remaining half");
        Walk(10, 0, false);
        Walk(11, 0, false);
        Walk(12, 0, false);
        Assert.That(Walk(13, 0, true));
        Assert.That(Walk(13, 1, true), Is.False, "turned");
        Walk(13, 2, false);
        Walk(13, 3, false);
        Walk(13, 4, false);
        Assert.That(Walk(13, 5, true));
        Assert.That(Walk(13, 5, true), Is.False, "stopped");
    }

    [Test]
    public async Task StudentGetsCoverFromDryAttackersAndLearnsMarauderWithAthletics()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            var target = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            var water = SEntMan.System<CFWaterSystem>();
            var cover = SEntMan.System<CFCoverSystem>();
            var feat = Server.ProtoMan.Index(StudentofWaterId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFStudentofWater");
            var walker = Check(hero);
            Assert.That(cover.Cover(hero, target), Is.EqualTo(CFCover.None));
            Assert.That(water.AttackPenalty(hero, target, "Slashing", false), Is.EqualTo(-2));
            SEntMan.GetComponent<CFCombatantComponent>(hero).TrainedSkills.Add("Athletics");
            Assert.That(water.AttackPenalty(hero, target, "Slashing", false), Is.Zero);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(hero, target), Is.False);
            water.Enter(hero, walker, CFWaterState.Submerged);
            Assert.That(cover.Cover(hero, target), Is.EqualTo(CFCover.Standard));
            water.Enter(target, SEntMan.EnsureComponent<CFTerrainWalkerComponent>(target), CFWaterState.Swimming);
            Assert.That(cover.Cover(hero, target), Is.EqualTo(CFCover.None));
        });
    }

    [Test]
    public async Task SwimmingResistsAcidAndFireWithoutStackingAndMarauderProtectsMelee()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            var target = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            var water = SEntMan.System<CFWaterSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(bonuses.ModifyDamage(hero, "Acid", 8), Is.EqualTo(3));
            Assert.That(bonuses.ModifyDamage(hero, "Fire", 4), Is.Zero);
            Assert.That(bonuses.ModifyDamage(hero, "Cold", 8), Is.EqualTo(8));
            bonuses.AddResistance(hero, "Fire", 7, false, 60f);
            Assert.That(bonuses.ModifyDamage(hero, "Fire", 10), Is.EqualTo(3));
            Assert.That(water.AttackPenalty(hero, target, "Piercing", false), Is.Zero);
            Assert.That(water.AttackPenalty(hero, target, "Slashing", false), Is.EqualTo(-2));
            Assert.That(water.AttackPenalty(target, hero, "Bludgeoning", false), Is.EqualTo(-2));
            var warrior = Server.ProtoMan.Index(AquaticElfWarriorId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, warrior.Grants, "feat:CFAquaticElfWarrior");
            var familiarity = SEntMan.GetComponent<CFCombatantComponent>(hero).FamiliarWeapons;
            Assert.That(familiarity.Contains("CFLongspear"));
            Assert.That(familiarity.Contains("CFTrident"));
            Assert.That(water.AttackPenalty(hero, target, "Slashing", false), Is.Zero);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(hero, target));
            var feat = Server.ProtoMan.Index(UnderwaterMarauderId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFUnderwaterMarauder");
            Assert.That(water.AttackPenalty(hero, target, "Slashing", false), Is.Zero);
            Assert.That(SEntMan.System<CFConditionSystem>().IsOffGuardTo(hero, target), Is.False);
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Dry));
            Assert.That(bonuses.ModifyDamage(hero, "Acid", 8), Is.EqualTo(8));
            Assert.That(water.AttackPenalty(target, hero, "Bludgeoning", false), Is.Zero);
        });
    }

    [Test]
    public async Task SubmergedTargetShortensShotsAndWaterPenaltiesDoNotStack()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var target = Swimmer();
            var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(3, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(hero);
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
            var strikes = SEntMan.System<CFStrikeSystem>();
            var water = SEntMan.System<CFWaterSystem>();
            var bow = new CFStrikeWeaponStats(1, 6, "Piercing", "Simple", CFWeaponTraits.None, Ranged: true, RangeIncrementFeet: 20);
            var actions = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            int FirstShot(CFStrikeWeaponStats shot)
            {
                // RangedAttackModifier counts an attack. Compare only first attacks of a turn.
                actions.MapAttacks = 0;
                return strikes.RangedAttackModifier(hero, target, shot);
            }

            var dry = FirstShot(bow);
            Water(0, 0);
            Water(1, 0);
            Water(-1, 0);
            Water(0, 1);
            Water(0, -1);
            Assert.That(Check(target).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(FirstShot(bow), Is.EqualTo(dry));
            SEntMan.EnsureComponent<KnockedDownComponent>(target);
            Assert.That(Check(target).Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(FirstShot(bow), Is.EqualTo(dry - 2));
            var sling = bow with { DamageType = "Bludgeoning" };
            Assert.That(FirstShot(sling), Is.EqualTo(dry - 4));
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.AttackRoll, CFBonusType.Circumstance, -1, 60f);
            Assert.That(FirstShot(sling), Is.EqualTo(dry - 4));
            Assert.That(water.RangeIncrement(target, hero, 20), Is.EqualTo(10));
        });
    }

    [Test]
    public async Task FireIsBlockedBeforePaymentExceptForMarinersIgnition()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            Water(1, 0);
            Water(-1, 0);
            Water(0, 1);
            Water(0, -1);
            var hero = Swimmer();
            var ignition = SEntMan.SpawnAttachedTo("CFIgnition", _map.Local(0, 0));
            var flame = SEntMan.SpawnAttachedTo("CFBreatheFire", _map.Local(0, 0));
            var spells = SEntMan.System<CFSpellSystem>();
            var cast = SEntMan.GetComponent<CFSpellComponent>(ignition);
            bool Allowed(EntityUid source)
            {
                var attempt = new ActionAttemptEvent(hero, hero);
                SEntMan.EventBus.RaiseLocalEvent(source, ref attempt);
                return !attempt.Cancelled;
            }

            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(Allowed(ignition));
            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(Allowed(ignition), Is.False);
            Assert.That(spells.TrySpend(hero, (ignition, cast)), Is.False);
            var feat = Server.ProtoMan.Index(MarinersFireId);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFMarinersFire");
            Assert.That(Allowed(ignition));
            Assert.That(Allowed(flame), Is.False);
        });
    }

    [Test]
    public async Task OnlySubmersionLimitsAirAndSurfacingResetsTheTimer()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            var hero = Swimmer();
            var timing = Server.ResolveDependency<IGameTiming>();
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Constitution] = 2;
            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming), "Shoreline");
            Water(1, 0);
            Water(-1, 0);
            Water(0, 1);
            Water(0, -1);
            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(walker.AirUntil - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(42)));

            var breathing = SEntMan.System<CFWaterSystem>();
            Assert.That(breathing.NeedsAir(hero, walker));
            var actions = SEntMan.System<CFActionPoolSystem>();
            actions.CountAttack(hero);
            actions.CountAttack(hero);
            Assert.That(walker.AirUntil - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(36)));
            var critical = new CFDamagedEvent(hero, 1, "Piercing", CriticalHit: true);
            SEntMan.EventBus.RaiseLocalEvent(hero, ref critical);
            Assert.That(walker.AirUntil - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(30)));
            var args = new CFEffectArgs
            {
                User = hero, Target = hero, Source = hero, Degree = CFDegree.CriticalFailure,
                Defense = CFDefenseType.Reflex, BasicSave = true,
            };
            var damage = new CFDamageEffect { Flat = 1, DamageType = "Cold" };
            damage.Apply(SEntMan, args);
            damage.Apply(SEntMan, args);
            Assert.That(walker.AirUntil - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(24)));
            var spell = SEntMan.SpawnAttachedTo("CFIgnition", _map.Local(0, 0));
            var cast = new CFSpellCastEvent(spell);
            SEntMan.EventBus.RaiseLocalEvent(hero, ref cast);
            Assert.That(walker.AirUntil, Is.EqualTo(timing.CurTime));
            SEntMan.RemoveComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Swimming));
            Assert.That(walker.AirUntil, Is.EqualTo(TimeSpan.Zero));

            Heritage(hero, "Undine");
            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Submerged));
            Assert.That(breathing.NeedsAir(hero, walker), Is.False);
            Assert.That(walker.AirUntil, Is.EqualTo(TimeSpan.Zero));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task RescuingADrowningCreaturePreservesOtherSleep(bool withoutLungs, bool alreadyAsleep)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        EntityUid hero = default;
        var effects = SEntMan.System<StatusEffectsSystem>();
        var sleep = SEntMan.System<SleepingSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        await Server.WaitAssertion(() =>
        {
            Water(0, 0);
            Water(1, 0);
            Water(-1, 0);
            Water(0, 1);
            Water(0, -1);
            hero = Swimmer();
            if (withoutLungs)
                SEntMan.RemoveComponent<RespiratorComponent>(hero);
            if (alreadyAsleep)
                Assert.That(sleep.TrySleeping(hero));

            SEntMan.EnsureComponent<KnockedDownComponent>(hero);
            var walker = Check(hero);
            Assert.That(walker.Water, Is.EqualTo(CFWaterState.Submerged));
            SEntMan.System<CFBonusSystem>().AddBonus(hero, CFBonusStat.Fortitude, CFBonusType.Untyped, 100, 60f);
            walker.AirUntil = timing.CurTime;
        });
        await Pair.RunSeconds(0.25f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(effects.HasStatusEffect(hero, "CFStatusDrowning"));
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero));
            Assert.That(sleep.TryWaking(hero), Is.False);
            var walker = Check(hero);
            Assert.That(walker.DrowningSaves, Is.Zero);
            walker.NextDrowningSave = timing.CurTime;
        });
        await Pair.RunSeconds(0.25f);
        await Server.WaitAssertion(() =>
        {
            var walker = Check(hero);
            Assert.That(walker.DrowningSaves, Is.EqualTo(1));
            Assert.That(walker.NextDrowningSave - timing.CurTime, Is.InRange(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6)));
            SEntMan.SpawnAttachedTo("CFBridgeWooden", _map.Local(0, 0));
            Assert.That(Check(hero).Water, Is.EqualTo(CFWaterState.Dry));
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(effects.HasStatusEffect(hero, "CFStatusDrowning"), Is.False);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(hero), Is.EqualTo(alreadyAsleep));
            Assert.That(Check(hero).DrowningSaves, Is.Zero);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.EqualTo(10));
        });
    }
}
