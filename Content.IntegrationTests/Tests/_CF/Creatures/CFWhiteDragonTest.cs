using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFWhiteDragonSystem))]
public sealed class CFWhiteDragonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    private EntityUid Adventurer(CFDevMap map, int x)
    {
        var uid = SEntMan.SpawnAttachedTo("MobHuman", map.Local(x, 0));
        var combat = SEntMan.EnsureComponent<CFCombatantComponent>(uid);
        combat.MaxHp = combat.CurrentHp = 200;
        combat.PrintedWill = -100;
        combat.PrintedReflex = -100;
        return uid;
    }

    [Test]
    public async Task BreathAndTailUseDifferentReach()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var dragon = SEntMan.SpawnAttachedTo("CFMobYoungWhiteDragon", map.Local(0, 0));
            var far = Adventurer(map, 5);
            var breath = SEntMan.System<CFBreathWeaponSystem>();
            Assert.That(breath.TryGetBreathFor(dragon, far, out var frost));
            Assert.That(breath.TryBreathe(dragon, frost, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(far)));
            Assert.That(200 - SEntMan.GetComponent<CFCombatantComponent>(far).CurrentHp, Is.InRange(7, 84));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(dragon).Stamina, Is.EqualTo(1));
            Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(frost.Comp));
            var attacks = SEntMan.GetComponent<CFMonsterAttacksComponent>(dragon);
            var system = SEntMan.System<CFMonsterAttackSystem>();
            Assert.That(system.ReachFeet(attacks.Attacks[0]), Is.EqualTo(10));
            Assert.That(system.ReachFeet(attacks.Attacks[2]), Is.EqualTo(15));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(dragon).FlySpeedFeet, Is.EqualTo(80));
        });
    }

    [Test]
    public async Task BloodUsesReactionAndPresenceDoesNotRepeatOnReentry()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var dragon = SEntMan.SpawnAttachedTo("CFMobYoungWhiteDragon", map.Local(0, 0));
            var hero = Adventurer(map, 1);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var effects = SEntMan.System<CFEffectSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            // Frightful Presence is an effect of the dragon's aura.
            var auras = SEntMan.System<CFAuraSystem>();
            var aura = SEntMan.GetComponent<CFAuraComponent>(dragon);
            auras.RefreshNow(dragon);
            Assert.That(conditions.Frightened(hero), Is.InRange(2, 4));
            Assert.That(aura.EnemySizes, Is.Empty, "The presence draws no border.");
            conditions.ReduceFrightened(hero, 4);

            // Out and back in within the minute.
            foreach (var entry in auras.Entries(aura))
            {
                entry.Inside.Clear();
            }

            auras.RefreshNow(dragon);
            Assert.That(conditions.Frightened(hero), Is.Zero);

            effects.DealDamage(hero, dragon, 5, "Cold", false);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(dragon).CurrentHp, Is.EqualTo(115));
            effects.DealDamage(hero, dragon, 1, "Fire", false);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(dragon).CurrentHp, Is.EqualTo(109));
            Assert.That(combat.CurrentHp, Is.EqualTo(200));
            Assert.That(SEntMan.System<CFBeastTechniqueSystem>().TryTail(dragon, hero), Is.False);
            effects.DealDamage(hero, dragon, 1, "Slashing", false);
            Assert.That(200 - combat.CurrentHp, Is.InRange(1, 6));
            Assert.That(conditions.Has(hero, CFConditionKind.Slowed));
            var after = combat.CurrentHp;
            effects.DealDamage(hero, dragon, 1, "Piercing", false);
            Assert.That(combat.CurrentHp, Is.EqualTo(after));
        });
    }
}
