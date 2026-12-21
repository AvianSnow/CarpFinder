using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
public sealed class CFCompanionSupportTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    private CFDevMap _map = default!;
    private CFCompanionSupportSystem Support => SEntMan.System<CFCompanionSupportSystem>();

    private EntityUid Summon(string id, out EntityUid pet)
    {
        var owner = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(owner).Size = CFSize.Small;
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(owner);
        SEntMan.System<CFActionPoolSystem>().Ensure(owner);
        var build = new CFCharacterBuildData { Class = "Ranger", ClassFeat = "CFAnimalCompanionRanger", PetId = id };
        SEntMan.System<CFCharacterSpawnSystem>().EnsureCompanion(owner, build, 1);
        pet = SEntMan.GetComponent<CFCompanionSupportComponent>(owner).Pet;
        Assert.That(SEntMan.GetComponent<CFCompanionComponent>(pet).PetId, Is.EqualTo(id));
        return owner;
    }

    private EntityUid Foe(int x)
    {
        var uid = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(x, 0));
        var combat = SEntMan.EnsureComponent<CFCombatantComponent>(uid);
        combat.MaxHp = combat.CurrentHp = 500;
        combat.ArmorClass = -100;
        return uid;
    }

    private void Command(EntityUid owner)
    {
        var actions = SEntMan.System<SharedActionsSystem>();
        var action = actions.GetActions(owner).Single(a => SEntMan.HasComponent<CFCompanionSupportActionComponent>(a.Owner));
        actions.PerformAction(owner, action, new CFActivityInstantEvent());
    }

    [Test]
    public async Task ElkFrightensOnlyOnADamagingStrikeWithinItsReach()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetElk", out var elk);
            var foe = Foe(2);
            var other = Foe(4);
            var conditions = SEntMan.System<CFConditionSystem>();
            Command(owner);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(2f));
            Support.NoteHit(owner, foe, 0);
            Support.NoteHit(owner, other, 5);
            Assert.That(conditions.Frightened(foe), Is.Zero);
            Assert.That(conditions.Frightened(other), Is.Zero);
            var strikes = SEntMan.System<CFStrikeSystem>();
            strikes.PerformStrike(owner, foe, strikes.UnarmedStats(owner), owner, melee: true);
            Assert.That(conditions.Frightened(foe), Is.EqualTo(1));
            SEntMan.EventBus.RaiseLocalEvent(owner, new CFTurnRefilledEvent());
            Support.NoteHit(owner, elk, 5);
            Assert.That(conditions.Frightened(elk), Is.Zero);
        });
    }

    [Test]
    public async Task MountedHorseNeedsTenFeetBeforeEachStrike()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetHorse", out var horse);
            var foe = Foe(4);
            Command(owner);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(3f));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(owner, owner, horse));
            Command(owner);
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(horse, _map.Local(2, 0));
            Assert.That(Support.ChargeDamage(owner, foe, 2), Is.Zero);
            transform.SetCoordinates(horse, _map.Local(1, 0));
            transform.SetCoordinates(horse, _map.Local(2, 0));
            Assert.That(Support.ChargeDamage(owner, foe, 2), Is.EqualTo(4));
            Assert.That(Support.ChargeDamage(owner, foe, 2), Is.Zero);
        });
    }

    [Test]
    public async Task DraftLizardHelpsOneAttackAndRhinocerosAffectsOnlyTheFirstFoe()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var lizard = Summon("CFPetDraftLizard", out _);
            var rhino = Summon("CFPetRhinoceros", out _);
            var foe = Foe(2);
            var other = Foe(2);
            Command(lizard);
            Assert.That(Support.AttackBonus(lizard, foe), Is.EqualTo(1));
            Assert.That(Support.AttackBonus(lizard, foe), Is.Zero);
            Command(rhino);
            Support.NoteHit(rhino, foe, 5);
            Support.NoteHit(rhino, other, 5);
            Assert.That(SEntMan.System<CFConditionSystem>().Clumsy(foe), Is.EqualTo(1));
            Assert.That(SEntMan.System<CFConditionSystem>().Clumsy(other), Is.Zero);
        });
    }
}
