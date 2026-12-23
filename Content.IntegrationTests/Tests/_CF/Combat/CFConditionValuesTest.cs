using System;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Enfeebled, drained, doomed, fatigued, deafened, fascinated and stunned, and the fatigue a Rage can leave.</summary>
[TestFixture]
[TestOf(typeof(CFConditionSystem))]
public sealed class CFConditionValuesTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFConditionValuesHero
  components:
  - type: CFCombatant
    level: 3
    armorClass: 15
    maxHp: 30
    currentHp: 30
  - type: CFAbilityScore
  - type: CFCombatOptions
    canRage: true
    secondWind: true
  - type: CFActionPool
";

    private CFDevMap _map = default!;

    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Hero() => SEntMan.SpawnAttachedTo("CFConditionValuesHero", _map.Local(0, 0));

    private void Give(EntityUid hero, CFConditionKind kind, int value = 1, float seconds = 60f)
    {
        Conditions.ApplyCondition(hero, kind, value, seconds, hero, 0);
    }

    [Test]
    public async Task RegenerationProtectsAgainstTheActualDoomedThreshold()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Give(hero, CFConditionKind.Doomed, 2);
            var healing = SEntMan.EnsureComponent<CFFastHealingComponent>(hero);
            healing.PerPulse = 5;
            healing.DeactivatedBy.Add("Fire");
            var regeneration = SEntMan.System<CFFastHealingSystem>();
            Assert.That(regeneration.Active(hero), Is.False, "Fast healing alone cannot prevent death.");
            healing.Regeneration = true;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var dying = SEntMan.System<CFDyingSystem>();
            Assert.That(dying.DeathValue(hero), Is.EqualTo(2));
            dying.KnockOut(hero, combat, fromCriticalHit: true);
            Assert.That(combat.Dying, Is.EqualTo(1));
            dying.ApplyDamageWhileDown(hero, combat, criticalHit: true);
            Assert.That(combat.Dying, Is.EqualTo(1));
            regeneration.Deactivate(hero, "Fire");
            Assert.That(regeneration.Active(hero), Is.False);
            dying.ApplyDamageWhileDown(hero, combat, criticalHit: false);
            Assert.That(SEntMan.System<Content.Shared.Mobs.Systems.MobStateSystem>().IsDead(hero));
        });
    }

    [Test]
    public async Task EachConditionLowersWhatItShould()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int acBefore = 0, ac = 0, fortBefore = 0, fort = 0, perceptionBefore = 0, perception = 0, skill = 0;
        int deathBefore = 0, death = 0, enfeebled = 0, ended = -1;
        float stunned = 0f;
        await Server.WaitPost(() =>
        {
            var dying = SEntMan.System<CFDyingSystem>();
            var hero = Hero();
            acBefore = Conditions.ArmorClassModifier(hero);
            fortBefore = Conditions.DefenseModifier(hero, CFDefenseType.Fortitude);
            perceptionBefore = Conditions.DefenseModifier(hero, CFDefenseType.Perception);
            deathBefore = dying.DeathValue(hero);

            Give(hero, CFConditionKind.Fatigued);
            Give(hero, CFConditionKind.Drained, 2);
            Give(hero, CFConditionKind.Deafened);
            Give(hero, CFConditionKind.Fascinated);
            Give(hero, CFConditionKind.Doomed, 2);
            Give(hero, CFConditionKind.Enfeebled, 2);

            ac = Conditions.ArmorClassModifier(hero);
            fort = Conditions.DefenseModifier(hero, CFDefenseType.Fortitude);
            perception = Conditions.DefenseModifier(hero, CFDefenseType.Perception);
            skill = Conditions.SkillBonus(hero, "Diplomacy");
            death = dying.DeathValue(hero);
            enfeebled = Conditions.Value(hero, CFConditionKind.Enfeebled);

            Conditions.EndCondition(hero, CFConditionKind.Enfeebled);
            ended = Conditions.Value(hero, CFConditionKind.Enfeebled);

            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            SEntMan.System<CFActionPoolSystem>().Ensure(hero);
            var before = pool.Stamina;
            Give(hero, CFConditionKind.Stunned, 2, 0f);
            stunned = before - pool.Stamina;
        });

        Assert.Multiple(() =>
        {
            Assert.That(ac - acBefore, Is.EqualTo(-1), "Fatigued: -1 AC.");
            Assert.That(fort - fortBefore, Is.EqualTo(-2), "Drained 2 on Fortitude, and fatigue does not stack with it.");
            Assert.That(perception - perceptionBefore, Is.EqualTo(-2), "Deafened and fascinated do not stack.");
            Assert.That(skill, Is.EqualTo(-2), "Fascinated: -2 to skill checks.");
            Assert.That(death - deathBefore, Is.EqualTo(-2), "Doomed 2 dies two steps sooner.");
            Assert.That(enfeebled, Is.EqualTo(2));
            Assert.That(ended, Is.Zero);
            Assert.That(stunned, Is.EqualTo(2f), "Stunned 2 is two actions gone.");
        });
    }

    [Test]
    public async Task DurationStunBlocksActionsAndMovementUntilItExpires()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = Hero();
            var actions = SEntMan.System<CFActionPoolSystem>();
            actions.Ensure(hero);
            Give(hero, CFConditionKind.Slowed);
            Give(hero, CFConditionKind.Stunned, 0, 1f);
            Assert.That(actions.CanAffordActions(hero, 1), Is.False);
            Assert.That(Conditions.CannotCast(hero));
            Assert.That(Conditions.CannotActHostile(hero));
            var blocker = SEntMan.System<ActionBlockerSystem>();
            Assert.That(blocker.CanConsciouslyPerformAction(hero), Is.False);
            Assert.That(blocker.CanAttack(hero), Is.False);
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(hero).SprintSpeedModifier, Is.Zero);
        });

        await Server.WaitRunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            Assert.That(Conditions.Has(hero, CFConditionKind.Stunned), Is.False);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanConsciouslyPerformAction(hero));
            Assert.That(pool.MaxActions, Is.EqualTo(2), "The remaining slowed penalty still applies.");
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(hero).SprintSpeedModifier, Is.Positive);
        });
    }

    [Test]
    public async Task EndingAStunEarlyLeavesRestraintsAndOtherConditionsAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero();
            Give(hero, CFConditionKind.Restrained);
            Give(hero, CFConditionKind.Stunned, 0);
            Give(hero, CFConditionKind.Sickened);
            Assert.That(Conditions.Has(hero, CFConditionKind.Sickened));
            Assert.That(Conditions.EndCondition(hero, CFConditionKind.Stunned));
            Assert.That(Conditions.CannotCast(hero));
            Assert.That(Conditions.Has(hero, CFConditionKind.Sickened));
            Conditions.EndCondition(hero, CFConditionKind.Restrained);
            Assert.That(Conditions.CannotCast(hero), Is.False);
        });
    }

    [Test]
    public async Task EvenAMissedAttackBreaksFascinationForTheTargetAndItsParty()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var attacker = Hero();
            var target = Hero();
            var ally = Hero();
            var observer = Hero();
            SEntMan.EnsureComponent<CFPartyComponent>(target).Party = "Auditors";
            SEntMan.EnsureComponent<CFPartyComponent>(ally).Party = "Auditors";
            Give(target, CFConditionKind.Fascinated);
            Give(ally, CFConditionKind.Fascinated);
            Give(observer, CFConditionKind.Fascinated);
            SEntMan.GetComponent<CFCombatantComponent>(target).ArmorClass = 1000;
            var strikes = SEntMan.System<CFStrikeSystem>();
            strikes.PerformStrike(attacker, target, strikes.UnarmedStats(attacker), attacker, melee: true);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(target).CurrentHp, Is.EqualTo(30));
            Assert.That(Conditions.Has(target, CFConditionKind.Fascinated), Is.False);
            Assert.That(Conditions.Has(ally, CFConditionKind.Fascinated), Is.False);
            Assert.That(Conditions.Has(observer, CFConditionKind.Fascinated));
        });
    }

    [Test]
    public async Task AConditionRunsOut()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        var during = 0;
        await Server.WaitPost(() =>
        {
            hero = Hero();
            Give(hero, CFConditionKind.Enfeebled, 1, 1f);
            during = Conditions.Value(hero, CFConditionKind.Enfeebled);
        });
        await Pair.RunSeconds(2f);

        var after = -1;
        await Server.WaitPost(() => after = Conditions.Value(hero, CFConditionKind.Enfeebled));

        Assert.Multiple(() =>
        {
            Assert.That(during, Is.EqualTo(1));
            Assert.That(after, Is.Zero);
        });
    }

    [Test]
    public async Task SecondWindLeavesTheBarbarianFatigued()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int afterFirst = -1, afterSecond = -1, rounds = 0;
        await Server.WaitPost(() =>
        {
            var activities = SEntMan.System<CFActivitySystem>();
            var hero = Hero();

            // The first Rage takes its temporary Hit Points on time, so nothing is owed.
            activities.SetRaging(hero, true);
            rounds = activities.RageRoundsLeft(hero);
            activities.SetRaging(hero, false);
            afterFirst = Conditions.Value(hero, CFConditionKind.Fatigued);

            // The second comes within the minute, and Second Wind takes them anyway.
            activities.SetRaging(hero, true);
            activities.SetRaging(hero, false);
            afterSecond = Conditions.Value(hero, CFConditionKind.Fatigued);
        });

        Assert.Multiple(() =>
        {
            Assert.That(rounds, Is.EqualTo(10), "A minute of Rage is 10 rounds.");
            Assert.That(afterFirst, Is.Zero);
            Assert.That(afterSecond, Is.EqualTo(1));
        });
    }

    /// <summary>A fight begins with the first attack after a quiet spell, which is what stands in for initiative.</summary>
    [Test]
    public async Task OverlappingOffGuardKeepsTheLongerDurationPerAttacker()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid target = default, first = default, second = default, third = default;
        await Server.WaitAssertion(() =>
        {
            target = Hero();
            first = Hero();
            second = Hero();
            third = Hero();
            Conditions.SetOffGuardTo(target, first, 6f);
            Conditions.SetOffGuardTo(target, first, 1f);
            Conditions.SetOffGuardTo(target, second, 1f);
            Conditions.SetOffGuardTo(target, second, 6f);
            Conditions.SetOffGuardTo(target, third, 1f);
            Assert.That(Conditions.IsOffGuardTo(target, third));
        });

        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.IsOffGuardTo(target, first));
            Assert.That(Conditions.IsOffGuardTo(target, second));
            Assert.That(Conditions.IsOffGuardTo(target, third), Is.False);
        });
        await Pair.RunSeconds(5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.IsOffGuardTo(target, first), Is.False);
            Assert.That(Conditions.IsOffGuardTo(target, second), Is.False);
        });
    }

    [Test]
    public async Task AFightBeginsWithTheFirstAttack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool raged = false, fighting = false, surprised = false, readyFoe = true;
        await Server.WaitPost(() =>
        {
            var fights = SEntMan.System<CFFightSystem>();
            var barbarian = Hero();
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(barbarian);
            options.QuickTempered = true;
            var attacker = Hero();
            fights.NoteAttack(attacker, barbarian);
            raged = options.Raging;
            fighting = fights.IsFighting(barbarian);

            var rogue = Hero();
            SEntMan.GetComponent<CFCombatOptionsComponent>(rogue).SurpriseAttack = true;
            var quiet = Hero();
            fights.NoteAttack(rogue, quiet);
            surprised = Conditions.IsOffGuardTo(quiet, rogue);

            // The barbarian is already in a fight, so it has acted.
            var second = Hero();
            SEntMan.GetComponent<CFCombatOptionsComponent>(second).SurpriseAttack = true;
            fights.NoteAttack(second, barbarian);
            readyFoe = Conditions.IsOffGuardTo(barbarian, second);
        });

        Assert.Multiple(() =>
        {
            Assert.That(raged, Is.True, "Quick-Tempered rages as the fight begins.");
            Assert.That(fighting, Is.True);
            Assert.That(surprised, Is.True, "Surprise Attack: a creature that has not acted is off-guard.");
            Assert.That(readyFoe, Is.False, "Not one that is already fighting.");
        });
    }

    [Test]
    public async Task OnlyTheFirstAttackingRogueSurprisesAfterThirtyQuietSeconds()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            first = Hero();
            second = Hero();
            SEntMan.GetComponent<CFCombatOptionsComponent>(first).SurpriseAttack = true;
            SEntMan.GetComponent<CFCombatOptionsComponent>(second).SurpriseAttack = true;
            SEntMan.System<CFFightSystem>().NoteAttack(first, second);
            Assert.That(Conditions.IsOffGuardTo(second, first), Is.True);
            Assert.That(Conditions.IsOffGuardTo(first, second), Is.False);
            var until = SEntMan.GetComponent<CFConditionComponent>(second).OffGuardUntil[first];
            Assert.That(until - Server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(6)));
        });

        await Pair.RunSeconds(6.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Conditions.IsOffGuardTo(second, first), Is.False);
            var fights = SEntMan.System<CFFightSystem>();
            var a = SEntMan.GetComponent<CFFightComponent>(first);
            var b = SEntMan.GetComponent<CFFightComponent>(second);
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            a.LastFought = b.LastFought = now - TimeSpan.FromSeconds(29);
            fights.NoteAttack(second, first);
            Assert.That(Conditions.IsOffGuardTo(first, second), Is.False);
            a.LastFought = b.LastFought = now - TimeSpan.FromSeconds(30);
            fights.NoteAttack(second, first);
            Assert.That(Conditions.IsOffGuardTo(first, second), Is.True);
            Assert.That(Conditions.IsOffGuardTo(second, first), Is.False);
        });
    }

    [Test]
    public async Task HuntPreyWithMonsterHunterRecallsKnowledgeForFree()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool couldBefore = false, canAfter = true;
        float spent = -1f;
        await Server.WaitPost(() =>
        {
            var ranger = Hero();
            var prey = Hero();
            SEntMan.GetComponent<CFCombatOptionsComponent>(ranger).MonsterHunter = true;
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(ranger);
            SEntMan.System<CFActionPoolSystem>().Ensure(ranger);
            var before = pool.Stamina;
            couldBefore = Conditions.CanRecall(ranger, prey);

            SEntMan.System<CFActivitySystem>().Mark(ranger, prey, prey: true);
            spent = before - pool.Stamina;
            canAfter = Conditions.CanRecall(ranger, prey);
        });

        Assert.Multiple(() =>
        {
            Assert.That(couldBefore, Is.True);
            Assert.That(canAfter, Is.False, "The one try at this creature was made with the Hunt Prey.");
            Assert.That(spent, Is.Zero, "It cost no action of its own.");
        });
    }
}
