using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFWarbandSystem))]
public sealed class CFWarbandTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("CFOrcScrapper", "CFOrcKnuckleDagger", false)]
    [TestCase("CFOrcVeteran", "CFOrcNecksplitter", true)]
    [TestCase("CFOrcCommander", "CFGreatclub", true)]
    public async Task FerocityNeedsAReactionAndStopsAtThreeWounds(string id, string weapon, bool reactive)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var orc = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(orc);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(orc);
            Assert.That(options.ReactiveStrike, Is.EqualTo(reactive));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryGetActiveItem(orc, out var item));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype?.ID, Is.EqualTo(weapon));
            var dying = SEntMan.System<CFDyingSystem>();
            for (var wound = 1; wound <= 3; wound++)
            {
                Assert.That(dying.KnockOut(orc, combat, false), Is.False);
                Assert.That(combat.CurrentHp, Is.EqualTo(1));
                Assert.That(combat.Wounded, Is.EqualTo(wound));
                Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
                SEntMan.EventBus.RaiseLocalEvent(orc, new CFTurnRefilledEvent());
            }

            Assert.That(dying.KnockOut(orc, combat, false));
            Assert.That(combat.CurrentHp, Is.Zero);
        });
    }

    [Test]
    public async Task BattleCryAppliesToOrcsOnlyAndEndsOnTheCommandersTurn()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var chief = SEntMan.SpawnAttachedTo("CFOrcCommander", map.Local(0, 0));
            var orc = SEntMan.SpawnAttachedTo("CFOrcVeteran", map.Local(2, 0));
            var goblin = SEntMan.SpawnAttachedTo("CFMobGoblinWarriorMelee", map.Local(3, 0));
            var system = SEntMan.System<CFWarbandSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(system.TryBattleCry(chief));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(chief).Stamina, Is.EqualTo(2f));
            Assert.That(bonuses.Total(chief, CFBonusStat.AttackRoll), Is.EqualTo(1));
            Assert.That(bonuses.Total(orc, CFBonusStat.Damage), Is.EqualTo(1));
            Assert.That(bonuses.Total(goblin, CFBonusStat.Damage), Is.Zero);
            SEntMan.EventBus.RaiseLocalEvent(chief, new CFTurnRefilledEvent());
            Assert.That(bonuses.Total(orc, CFBonusStat.Damage), Is.Zero);
        });
    }

    [Test]
    public async Task FormationAndTheFirstCrossbowHit()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 5, 3), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var archer = SEntMan.SpawnAttachedTo("CFHobgoblinArcher", map.Local(1, 1));
            var system = SEntMan.System<CFWarbandSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var combat = SEntMan.GetComponent<CFCombatantComponent>(archer);
            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(archer);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryGetActiveItem(archer, out var bow));
            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(bow!.Value, out var shot));
            Assert.That(CFMelee.AttackBonus(abilities, combat, shot, CFProficiencyRank.Trained), Is.EqualTo(14));
            Assert.That(CFMelee.DamageBonus(abilities, shot, combat), Is.EqualTo(2));
            Assert.That(shot.Reload, Is.EqualTo(1));
            Assert.That(system.FirstCrossbowHit(archer, shot));
            Assert.That(system.FirstCrossbowHit(archer, shot), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(archer, new CFTurnRefilledEvent());
            Assert.That(system.FirstCrossbowHit(archer, shot));
            var ally = SEntMan.SpawnAttachedTo("CFOrcScrapper", map.Local(0, 1));
            Assert.That(system.Formation(archer), Is.Zero);
            SEntMan.SpawnAttachedTo("CFOrcVeteran", map.Local(2, 1));
            Assert.That(conditions.ArmorClassModifier(archer), Is.EqualTo(1));
            Assert.That(conditions.DefenseModifier(archer, CFDefenseType.Reflex), Is.EqualTo(13));
            Assert.That(system.Formation(archer, areaReflex: true), Is.EqualTo(2));
            conditions.ApplyConcealed(ally, 5, false, 6f);
            Assert.That(conditions.TargetingDc(archer, ally), Is.Zero);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(ally, map.Local(4, 1));
            Assert.That(system.Formation(archer), Is.Zero);
        });
    }
}
