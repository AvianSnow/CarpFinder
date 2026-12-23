using System.Linq;
using Content.Server.CF.Combat;
using Content.Server.CF.GOAP;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.CF.Time;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Lighting;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFPlantMonsterSystem))]
public sealed class CFPlantMonsterTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    private CFCombatantComponent Stats(EntityUid mob) => SEntMan.GetComponent<CFCombatantComponent>(mob);

    [Test]
    public async Task PollenLineReachesPastConeAndAvoidsWalls()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var creeper = SEntMan.SpawnAttachedTo("CFMobYellowMuskCreeper", map.Local(0, 0));
            var far = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(5, 0));
            var side = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(5, 2));
            Stats(far).PrintedWill = -100;
            var breath = SEntMan.System<CFBreathWeaponSystem>();
            Assert.That(breath.TryGetBreathFor(creeper, far, out var line));
            Assert.That(SEntMan.GetComponent<CFAreaEffectComponent>(line).Shape, Is.EqualTo(CFAreaShape.Line));
            var transform = SEntMan.System<SharedTransformSystem>();
            Assert.That(breath.TryBreathe(creeper, line, transform.GetMapCoordinates(far)));
            Assert.That(SEntMan.HasComponent<CFPollenDrawComponent>(far));
            Assert.That(SEntMan.HasComponent<CFPollenExposureComponent>(side), Is.False);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(creeper).Stamina, Is.EqualTo(1));

            SEntMan.SpawnAtPosition("WallSolid", map.Local(4, 0));
            Assert.That(breath.WouldCatch(creeper, line, far), Is.False);
            var steering = SEntMan.System<CFGOAPSteeringSystem>();
            Assert.That(steering.TryLureStep(far, creeper, out var next));
            Assert.That(next.Position, Is.Not.EqualTo(transform.ToMapCoordinates(map.Local(4, 0)).Position));
            SEntMan.System<CFYellowMuskSystem>().Update(0f);
            Assert.That(transform.GetMapCoordinates(far).Position, Is.EqualTo(next.Position));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(far).Stamina, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task CreeperCanSpawnABrainDuringTheDriverTick()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitAssertion(() =>
        {
            var creeper = SEntMan.SpawnAttachedTo("CFMobYellowMuskCreeper", map.Local(0, 0));
            var victim = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            Stats(victim).PrintedFortitude = -100;
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(victim, CFConditionKind.Asleep, 1, 60, creeper, 18);
            conditions.ApplyCondition(victim, CFConditionKind.Stupefied, 4, 60, creeper, 18);
            var driver = SEntMan.System<CFGOAPDriverSystem>();
            var enabled = config.GetCVar(CCVars.NPCEnabled);
            try
            {
                config.SetCVar(CCVars.NPCEnabled, true);
                Assert.That(driver.Wake(creeper));
                var brain = SEntMan.GetComponent<CFGOAPComponent>(creeper);
                brain.Target = victim;
                brain.NextThink = System.TimeSpan.MaxValue;
                brain.Plan.Clear();
                brain.Plan.Add("Breathe");
                brain.Step = 0;
                driver.Update(0.016f);
                Assert.That(SEntMan.IsQueuedForDeletion(victim));
                var thralls = SEntMan.EntityQueryEnumerator<CFYellowMuskThrallComponent, CFGOAPComponent>();
                Assert.That(thralls.MoveNext(out _, out var link, out _));
                Assert.That(link!.ParentCreeper, Is.EqualTo(creeper));
            }
            finally
            {
                config.SetCVar(CCVars.NPCEnabled, enabled);
            }
        });
    }

    [Test]
    public async Task BoreRequiresEligibleHumanoidAndTurnsItIntoLinkedThrallAtFive()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var creeper = SEntMan.SpawnAttachedTo("CFMobYellowMuskCreeper", map.Local(0, 0));
            var victim = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var plants = SEntMan.System<CFPlantMonsterSystem>();
            var musk = SEntMan.System<CFYellowMuskSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(creeper);
            Assert.That(musk.TryBore(creeper, victim), Is.False);
            Assert.That(pool.Stamina, Is.EqualTo(3));
            Stats(victim).PrintedWill = -100;
            Stats(victim).PrintedFortitude = -100;
            plants.Pollen(creeper, victim, 20);
            Assert.That(musk.CanBore(creeper, victim));
            Assert.That(musk.TryBore(creeper, victim));
            Assert.That(conditions.Stupefied(victim), Is.InRange(1, 2));
            Assert.That(conditions.Has(victim, CFConditionKind.Fascinated));
            Assert.That(pool.Stamina, Is.Zero);

            var other = SEntMan.SpawnAttachedTo("CFMobYellowMuskCreeper", map.Local(3, 0));
            conditions.ApplyCondition(victim, CFConditionKind.Stupefied, 4, 60, creeper, 18);
            Assert.That(musk.TryBore(other, victim));
            Assert.That(musk.CanBore(creeper, victim), Is.False, "A body awaiting deletion cannot transform twice.");
            var asleep = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(0, 1));
            conditions.ApplyCondition(asleep, CFConditionKind.Asleep, 1, 60, creeper, 18);
            Assert.That(musk.CanBore(creeper, asleep), "Sleep keeps a knockout timer instead of a condition value.");
            var thralls = SEntMan.EntityQueryEnumerator<CFYellowMuskThrallComponent>();
            var linked = 0;
            while (thralls.MoveNext(out var thrall))
            {
                if (thrall.ParentCreeper == other)
                    linked++;
            }
            Assert.That(linked, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ThrallGainsReachOnlyWhenBadlyWoundedAndUsesItsCreepersPollen()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var thrall = SEntMan.SpawnAttachedTo("CFMobYellowMuskThrall", map.Local(0, 0));
            var attacker = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(1, 0));
            var other = SEntMan.SpawnAttachedTo("CFMobYellowMuskThrall", map.Local(4, 0));
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(thrall);
            Assert.That(CFReactions.CanSpend(options, CFReactions.Strike), Is.False);
            var effects = SEntMan.System<CFEffectSystem>();
            var attacks = SEntMan.System<CFMonsterAttackSystem>();
            var fist = SEntMan.GetComponent<CFMonsterAttacksComponent>(thrall).Attacks[0];
            effects.DealDamage(attacker, thrall, 7, "Slashing", false);
            Assert.That(attacks.ReachFeet(fist), Is.EqualTo(5));
            effects.DealDamage(attacker, thrall, 1, "Slashing", false);
            Assert.That(attacks.ReachFeet(fist), Is.EqualTo(10));
            Assert.That(attacks.ReachFeet(SEntMan.GetComponent<CFMonsterAttacksComponent>(other).Attacks[0]), Is.EqualTo(5));
            var plants = SEntMan.System<CFPlantMonsterSystem>();
            Stats(attacker).PrintedWill = -100;
            plants.Pollen(thrall, attacker, 14);
            Assert.That(SEntMan.HasComponent<CFPollenExposureComponent>(attacker), Is.False);
            var parent = SEntMan.SpawnAttachedTo("CFMobYellowMuskCreeper", map.Local(-1, 0));
            plants.Pollen(thrall, attacker, 14);
            Assert.That(SEntMan.GetComponent<CFPollenExposureComponent>(attacker).Creeper, Is.EqualTo(parent));
            Assert.That(SEntMan.System<CFConditionSystem>().Has(attacker, CFConditionKind.Fascinated));
        });
    }

    [Test]
    public async Task LeshyShotsCarryEnsnareAndSpores()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var gourd = SEntMan.SpawnAttachedTo("CFMobGourdLeshy", map.Local(0, 0));
            var fungus = SEntMan.SpawnAttachedTo("CFMobFungusLeshy", map.Local(1, 0));
            var target = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(6, 0));
            Stats(target).PrintedReflex = -100;
            Stats(target).PrintedFortitude = -100;
            var shots = SEntMan.System<CFMonsterShotSystem>();
            Assert.That(shots.TryGetReady(gourd, out var seed));
            Assert.That(shots.TryGetReady(fungus, out var pod));
            Assert.That(shots.InRange(gourd, seed, target));
            var effects = SEntMan.System<CFEffectSystem>();
            effects.Run(SEntMan.GetComponent<CFDegreeEffectsComponent>(seed).Landed,
                new CFEffectArgs { User = gourd, Source = seed, Target = target });
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(target, CFBonusStat.Speed), Is.EqualTo(-10));
            effects.Run(SEntMan.GetComponent<CFDegreeEffectsComponent>(pod).Landed,
                new CFEffectArgs { User = fungus, Source = pod, Target = target });
            Assert.That(bonuses.HasPersistent(target, "Poison"));
            Assert.That(SEntMan.System<CFLightSystem>().Obscured(gourd, target), Is.EqualTo(CFObscured.Hidden));
            SEntMan.System<CFPlantMonsterSystem>().Spores(gourd, fungus);
            Assert.That(bonuses.HasPersistent(fungus, "Poison"), Is.False);
        });
    }

    [Test]
    public async Task RotAndFilthWaveUseTheCreaturesActualEffects()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var fungus = SEntMan.SpawnAttachedTo("CFMobVioletFungus", map.Local(0, 0));
            var mold = SEntMan.SpawnAttachedTo("CFMobSlimeMold", map.Local(1, 0));
            var victim = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var ooze = SEntMan.SpawnAttachedTo("CFMobSewerOoze", map.Local(3, 0));
            Stats(victim).PrintedFortitude = -100;
            Stats(victim).PrintedReflex = -100;
            var effects = SEntMan.System<CFEffectSystem>();
            var tentacle = SEntMan.GetComponent<CFMonsterAttacksComponent>(fungus).Attacks[0];
            effects.Run(tentacle.OnHit, new CFEffectArgs { User = fungus, Source = fungus, Target = victim });
            effects.Run(SEntMan.GetComponent<CFStrikeRiderComponent>(mold).OnHit,
                new CFEffectArgs { User = mold, Source = mold, Target = victim });
            var active = SEntMan.GetComponent<CFAfflictionsComponent>(victim).Active;
            Assert.That(active.Select(a => a.Id.Id), Is.EquivalentTo(new[] { "VioletRot", "SlimeRot" }));
            var rot = active.Single(a => a.Id.Id == "SlimeRot");
            var onset = rot.NextTick;
            var clocks = SEntMan.EntityQueryEnumerator<CFTimeComponent>();
            var secondsPerDay = clocks.MoveNext(out var clock) && clock.TryGetRealSeconds(86400, CFTimeScale.CarpFinder, out var seconds)
                ? seconds : 21600f;
            var days = (onset - Server.Timing.CurTime).TotalSeconds / secondsPerDay;
            Assert.That(days, Is.AnyOf(1d, 2d, 3d, 4d));
            SEntMan.System<CFAfflictionSystem>().Expose(victim, "SlimeRot");
            Assert.That(rot.NextTick, Is.EqualTo(onset));
            var actions = SEntMan.System<SharedActionsSystem>();
            var wave = actions.GetActions(ooze).Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActFilthWave");
            var before = Stats(victim).CurrentHp;
            actions.PerformAction(ooze, wave, new CFActivityInstantEvent());
            Assert.That(before - Stats(victim).CurrentHp, Is.InRange(1, 4));
            Assert.That(SEntMan.System<CFBonusSystem>().Total(victim, CFBonusStat.Speed), Is.EqualTo(-10));
            Assert.That(actions.IsCooldownActive(wave.Comp));
        });
    }

    [Test]
    public async Task ChangeShapeRootsTheLeshyAndItsBurstHealsOnlyItsKind()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var gourd = SEntMan.SpawnAttachedTo("CFMobGourdLeshy", map.Local(0, 0));
            var plant = SEntMan.SpawnAttachedTo("CFMobYellowMuskThrall", map.Local(1, 0));
            var fungus = SEntMan.SpawnAttachedTo("CFMobLumishLeshy", map.Local(2, 0));
            var languages = SEntMan.System<CFLanguageSystem>();
            Assert.That(languages.Understands(plant, "PlantSpeech"));
            Assert.That(languages.Understands(fungus, "FungusSpeech"));
            var actions = SEntMan.System<SharedActionsSystem>();
            var shape = actions.GetActions(gourd).Single(a => SEntMan.HasComponent<CFLeshyShapeActionComponent>(a));
            actions.PerformAction(gourd, shape, new CFActivityInstantEvent());
            Assert.That(SEntMan.GetComponent<CFLeshyComponent>(gourd).Rooted);
            var seed = actions.GetActions(gourd).Single(a => SEntMan.HasComponent<CFMonsterShotComponent>(a));
            var blocked = new ActionAttemptEvent(gourd, plant);
            SEntMan.EventBus.RaiseLocalEvent(seed.Owner, ref blocked);
            Assert.That(blocked.Cancelled, Is.True);
            var revert = new ActionAttemptEvent(gourd, null);
            SEntMan.EventBus.RaiseLocalEvent(shape.Owner, ref revert);
            Assert.That(revert.Cancelled, Is.False);
            Stats(plant).CurrentHp = 2;
            Stats(fungus).CurrentHp = 2;
            SEntMan.System<CFEffectSystem>().DealDamage(fungus, gourd, 100, "Slashing", false);
            Assert.That(Stats(plant).CurrentHp, Is.InRange(3, 10));
            Assert.That(Stats(fungus).CurrentHp, Is.EqualTo(2));
        });
    }
}
