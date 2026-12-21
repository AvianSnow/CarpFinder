using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFInjuryPoisonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string Item = "CFGiantCentipedeVenom";
    private const string Affliction = "GiantCentipedeVenom";
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    private EntityUid Hold(EntityUid hero, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, SEntMan.GetComponent<TransformComponent>(hero).Coordinates);
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false));
        return item;
    }

    [TestCase("CFDagger", 3, true)]
    [TestCase("CFLongsword", 3, true)]
    [TestCase("CFShortbow", 3, true)]
    [TestCase("CFClub", 3, false)]
    [TestCase("CFDagger", 1, false)]
    public async Task UseInHandCostsTwoActionsOnlyOnAValidWeapon(string id, int available, bool applied)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid dose = default;
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            dose = Hold(hero, Item);
            var weapon = Hold(hero, id);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            pool.Stamina = available;
            SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(hero, dose, checkCanUse: false, checkCanInteract: false);
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.EqualTo(applied));
            Assert.That(pool.Stamina, Is.EqualTo(applied ? available - 2 : available));
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(dose), Is.EqualTo(applied)));
    }

    [Test]
    public async Task ARealMeleeStrikeCarriesTheDamageTypeFromTheWeapon()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(hero).PrintedAttack = 100;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
            SEntMan.EnsureComponent<CFActionPoolComponent>(hero).Stamina = 3;
            var target = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(target).PrintedFortitude = -100;
            var weapon = Hold(hero, "CFDagger");
            var dose = Hold(hero, Item);
            SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(hero, dose, checkCanUse: false, checkCanInteract: false);
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon));
            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(weapon, out var stats));
            Assert.That(SEntMan.System<CFStrikeSystem>().PerformStrike(hero, target, stats, weapon, melee: true));
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.False);
            Assert.That(SEntMan.System<CFAfflictionSystem>().Stage(target, Affliction), Is.Not.Null);
        });
    }

    [TestCase(CFDegree.Success, "Piercing", 3, true, false)]
    [TestCase(CFDegree.CriticalSuccess, "Slashing", 6, true, false)]
    [TestCase(CFDegree.Success, "Piercing", 0, false, false)]
    [TestCase(CFDegree.Success, "Bludgeoning", 3, false, false)]
    [TestCase(CFDegree.Failure, "Piercing", 0, false, true)]
    [TestCase(CFDegree.CriticalFailure, "Piercing", 0, false, false)]
    public async Task TheFirstEligibleStrikeDeliversTheDose(CFDegree degree, string type, int damage, bool exposed, bool kept)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var target = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(target).PrintedFortitude = -100;
            var weapon = Hold(hero, "CFDagger");
            SEntMan.EnsureComponent<CFWeaponCoatingComponent>(weapon).Affliction = Affliction;
            var strike = new CFStrikeResolvedEvent(hero, target, degree, damage, true, type);
            SEntMan.EventBus.RaiseLocalEvent(weapon, ref strike);
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.EqualTo(kept));
            Assert.That(SEntMan.System<CFAfflictionSystem>().Stage(target, Affliction) != null, Is.EqualTo(exposed));
        });
    }
}
