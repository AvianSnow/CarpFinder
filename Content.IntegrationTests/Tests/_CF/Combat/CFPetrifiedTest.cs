using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFPetrifiedTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Hero(CFDevMap map, int x)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(x, 0));
        var combat = SEntMan.EnsureComponent<CFCombatantComponent>(hero);
        combat.Size = CFSize.Medium;
        combat.CurrentHp = 40;
        combat.MaxHp = 60;
        combat.ArmorClass = 21;
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
        SEntMan.System<CFActionPoolSystem>().Ensure(hero);
        return hero;
    }

    [Test]
    public async Task StoneKeepsHpAndUsesItsOwnArmorUntilReleased()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Hero(map, 0);
            var victim = Hero(map, 1);
            var bridge = SEntMan.System<CFCombatBridgeSystem>();
            var effects = SEntMan.System<CFEffectSystem>();
            var strikes = SEntMan.System<CFStrikeSystem>();
            var sight = SEntMan.GetComponent<BlindableComponent>(victim);
            Assert.That(sight.IsBlind, Is.False);
            Conditions.ApplyCondition(victim, CFConditionKind.Petrified, 1, 30f, caster, 20);
            Assert.That(Conditions.Incapacitated(victim));
            Assert.That(Conditions.Deafened(victim));
            Assert.That(sight.IsBlind);
            Assert.That(SEntMan.System<CFEncumbranceSystem>().ItemTenths(victim), Is.EqualTo(120));
            Assert.That(bridge.TryEnsureCombatTarget(victim, out var combat, out var hardness, out var isObject));
            Assert.That(isObject);
            Assert.That(hardness, Is.EqualTo(8));
            Assert.That(strikes.TryPreviewMelee(caster, victim, out var preview));
            Assert.That(preview.ArmorClass, Is.EqualTo(9));
            effects.DealDamage(caster, victim, 7, "Slashing", false);
            effects.DealDamage(caster, victim, 20, "Bleed", false);
            effects.Heal(caster, victim, 5);
            Assert.That(combat.CurrentHp, Is.EqualTo(40));
            effects.DealDamage(caster, victim, 14, "Bludgeoning", false);
            Assert.That(combat.CurrentHp, Is.EqualTo(34));

            Conditions.EndCondition(victim, CFConditionKind.Petrified);
            Assert.That(bridge.IsObjectTarget(victim), Is.False);
            Assert.That(Conditions.Incapacitated(victim), Is.False);
            Assert.That(sight.IsBlind, Is.False);
            Assert.That(combat.ArmorClass, Is.EqualTo(21));
            Assert.That(combat.CurrentHp, Is.EqualTo(34));
            effects.Heal(caster, victim, 3);
            Assert.That(combat.CurrentHp, Is.EqualTo(37));
        });
    }

    [Test]
    public async Task BreakingTheStatueKillsTheCreatureAndLeavesItsBody()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Hero(map, 0);
            var victim = Hero(map, 1);
            Conditions.ApplyCondition(victim, CFConditionKind.Petrified, 1, 30f, caster, 20);
            SEntMan.System<CFEffectSystem>().DealDamage(caster, victim, 48, "Bludgeoning", false);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(victim);
            Assert.That(combat.CurrentHp, Is.Zero);
            Assert.That(combat.Dying, Is.Zero);
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(victim));
            Assert.That(Conditions.Petrified(victim), Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(victim), Is.False);
        });
    }
}
