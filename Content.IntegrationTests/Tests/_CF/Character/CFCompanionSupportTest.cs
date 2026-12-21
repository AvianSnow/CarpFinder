using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.ZLevels.Ladder;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Ladder;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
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

    private void Command(EntityUid owner, bool push = false)
    {
        var actions = SEntMan.System<SharedActionsSystem>();
        var action = actions.GetActions(owner).Single(a =>
            SEntMan.TryGetComponent(a.Owner, out CFCompanionSupportActionComponent? action) && action.Push == push);
        actions.PerformAction(owner, action, new CFActivityInstantEvent());
    }

    private void CommandTarget(EntityUid owner, EntityUid target)
    {
        var actions = SEntMan.System<SharedActionsSystem>();
        var action = actions.GetActions(owner).Single(a => SEntMan.HasComponent<CFCompanionSupportActionComponent>(a.Owner));
        actions.PerformAction(owner, action, new CFActivityTargetEvent { Target = target });
    }

    [Test]
    public async Task CamelSpitsFromItsOwnPositionWithoutDamage()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetCamel", out _);
            var far = Foe(4);
            var near = Foe(3);
            var conditions = SEntMan.System<CFConditionSystem>();
            CommandTarget(owner, far);
            Assert.That(conditions.Value(far, CFConditionKind.Dazzled), Is.Zero);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(3f));
            CommandTarget(owner, near);
            Assert.That(conditions.Value(near, CFConditionKind.Dazzled), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(near).CurrentHp, Is.EqualTo(500));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(2f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OozeReachesOnlyLooseItemsAndCanDropAtFeet(bool full)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetOozeformChair", out _);
            var other = Foe(2);
            var hands = SEntMan.System<SharedHandsSystem>();
            var held = SEntMan.SpawnAttachedTo("CFHoodedLantern", _map.Local(2, 0));
            Assert.That(hands.TryPickupAnyHand(other, held));
            CommandTarget(owner, held);
            Assert.That(hands.IsHolding(other, held));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(3f));

            if (full)
            {
                for (var i = 0; i < 2; i++)
                    Assert.That(hands.TryPickupAnyHand(owner, SEntMan.SpawnAttachedTo("CFHoodedLantern", _map.Local(0, 0))));
            }

            var loose = SEntMan.SpawnAttachedTo("CFHoodedLantern", _map.Local(4, 0));
            CommandTarget(owner, loose);
            Assert.That(hands.IsHolding(owner, loose), Is.EqualTo(!full));
            var transform = SEntMan.System<SharedTransformSystem>();
            Assert.That(transform.GetMapCoordinates(loose), Is.EqualTo(transform.GetMapCoordinates(owner)));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task OnlyTheOwnerCanDrawFromTheAugdunarsBags()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetAugdunar", out var pet);
            var stranger = Foe(2);
            var bags = SEntMan.SpawnAttachedTo("CFPetSaddlebagsItem", _map.Local(1, 0));
            Assert.That(SEntMan.System<CFCharacterSpawnSystem>().WearPetGear(pet, bags));
            var item = SEntMan.SpawnAttachedTo("CFHoodedLantern", _map.Local(1, 0));
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(bags, item, out _));

            Verb? Draw(EntityUid user) => SEntMan.System<SharedVerbSystem>()
                .GetLocalVerbs(pet, user, typeof(EquipmentVerb)).SingleOrDefault(v => v.Text.StartsWith("Draw "));
            Assert.That(Draw(stranger), Is.Null);
            Assert.That(Support.TryDraw(stranger, pet, item), Is.False);
            Draw(owner)!.Act!();
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(owner, item));
            Assert.That(Draw(owner), Is.Null);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(2f));
        });
    }

    [TestCase("CFPetChetamog", CFTerrainCause.Plants, true, false, 1f)]
    [TestCase("CFPetChetamog", CFTerrainCause.Plants, false, true, 0.5f)]
    [TestCase("CFPetChetamog", CFTerrainCause.Stone, false, false, 0.5f)]
    [TestCase("CFPetRootballChair", CFTerrainCause.Stone, false, true, 1f)]
    [TestCase("CFPetRootballChair", CFTerrainCause.Stone, true, false, 0.5f)]
    public async Task SupportsMovementUntilRefill(string id, CFTerrainCause cause, bool greater, bool magical, float expected)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon(id, out var pet);
            var ground = SEntMan.EnsureComponent<CFDifficultTerrainComponent>(Foe(1));
            ground.Cause = cause;
            ground.Greater = greater;
            ground.Magical = magical;
            var terrain = SEntMan.System<CFTerrainSystem>();
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(pet);
            Command(owner);
            terrain.Recheck(pet);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f));
            SEntMan.EventBus.RaiseLocalEvent(owner, new CFTurnRefilledEvent());
            terrain.Recheck(pet);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(greater ? 1f / 3f : 0.5f).Within(0.001f));
        });
    }

    [Test]
    public async Task LegchairProtectsAgainstAttacksFromBehindButNotAreaDamage()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetLegchair", out _);
            var foe = Foe(-1);
            var cover = SEntMan.System<CFCoverSystem>();
            Assert.That(cover.AcBonus(owner, foe, false), Is.Zero);
            Command(owner);
            Assert.That(cover.AcBonus(owner, foe, false), Is.EqualTo(1));
            Assert.That(cover.AcBonus(owner, foe, true), Is.EqualTo(1));
            Assert.That(cover.AcBonus(owner, foe, true, ignoreLesser: true), Is.Zero);
            Assert.That(cover.StealthBonus(owner, foe), Is.Zero);
        });
    }

    [Test]
    public async Task GoatSecuresTheClimbButStillCostsAnAction()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetGoat", out _);
            var wall = Foe(2);
            var ladder = SEntMan.EnsureComponent<CFLadderCheckComponent>(wall);
            ladder.Dc = 100;
            Command(owner);
            Assert.That(SEntMan.System<CFLadderCheckSystem>().TryGrip((wall, ladder), owner));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(owner).Stamina, Is.EqualTo(1f));
        });
    }

    [Test]
    public async Task GiraffeAllowsShoveWithFullHandsAndBeetleOffersTwoChoices()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var rider = Summon("CFPetGiraffe", out var giraffe);
            var foe = Foe(2);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(rider, rider, giraffe));
            for (var i = 0; i < 2; i++)
            {
                var item = SEntMan.SpawnAttachedTo("CFHoodedLantern", _map.Local(1, 0));
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(rider, item, checkActionBlocker: false));
            }
            var moves = SEntMan.System<CFManeuverSystem>();
            Assert.That(moves.Decide(rider, foe), Is.EqualTo(CFManeuver.None));
            Command(rider);
            Assert.That(moves.Decide(rider, foe), Is.EqualTo(CFManeuver.Shove));

            var master = Summon("CFPetBeetle", out var beetle);
            Assert.That(buckle.TryBuckle(master, master, beetle));
            Command(master);
            Support.NoteHit(master, foe, 1);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsOffGuardTo(foe, master));
            SEntMan.EventBus.RaiseLocalEvent(master, new CFTurnRefilledEvent());
            Command(master, push: true);
            Assert.That(SEntMan.GetComponent<CFCompanionSupportComponent>(master).Push);
            var other = Foe(2);
            Support.NoteHit(master, other, 1);
            Assert.That(conditions.IsOffGuardTo(other, master), Is.False);
        });
    }

    [Test]
    public async Task BrushingDanderDoesNotCureOtherSickness()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetGoblinDog", out _);
            var foe = Foe(2);
            SEntMan.System<CFActionPoolSystem>().Ensure(foe);
            var conditions = SEntMan.System<CFConditionSystem>();
            var cond = conditions.Ensure(foe);
            var actions = SEntMan.System<SharedActionsSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Command(owner);
            Support.NoteHit(owner, foe, 1);
            Assert.That(cond.SickenedValue, Is.EqualTo(1));
            Assert.That(cond.RetchAction, Is.Null);
            conditions.ApplyCondition(foe, CFConditionKind.Sickened, 2, 60f, owner, 15);
            Assert.That(cond.SickenedValue, Is.EqualTo(2));
            var brush = actions.GetActions(foe).Single(a => a.Owner == cond.BrushAction);
            actions.PerformAction(foe, brush, new CFActivityInstantEvent());
            Assert.That(cond.BrushAction, Is.Null);
            Assert.That(cond.SickenedValue, Is.EqualTo(2));
            Assert.That(bonuses.Total(foe, CFBonusStat.Saves), Is.EqualTo(-2));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(foe).Stamina, Is.EqualTo(2f));
            conditions.EndCondition(foe, CFConditionKind.Sickened);
            Assert.That(cond.SickenedValue, Is.Zero);
            Assert.That(cond.RetchAction, Is.Null);
            Assert.That(bonuses.Total(foe, CFBonusStat.Saves), Is.Zero);
        });
    }

    [Test]
    public async Task ElephantAffectsTheFirstTargetsHearingOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetElephant", out _);
            var first = Foe(2);
            var second = Foe(2);
            var conditions = SEntMan.System<CFConditionSystem>();
            var perception = conditions.PerceptionModifier(first);
            Command(owner);
            Support.NoteHit(owner, first, 3);
            Support.NoteHit(owner, second, 3);
            Assert.That(conditions.HearingPenalty(first), Is.EqualTo(4));
            Assert.That(conditions.HearingPenalty(second), Is.Zero);
            Assert.That(conditions.PerceptionModifier(first), Is.EqualTo(perception));
            Assert.That(conditions.Deafened(first), Is.False);
        });
    }

    [Test]
    public async Task MonitorThreatensManipulationAndDeafnessInterferesWithAuditoryActions()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var owner = Summon("CFPetMonitorLizard", out _);
            var foe = Foe(2);
            var conditions = SEntMan.System<CFConditionSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var song = actions.AddAction(owner, new Robust.Shared.Prototypes.EntProtoId("CFActGoblinSong"))!.Value;
            var fangs = actions.AddAction(foe, new Robust.Shared.Prototypes.EntProtoId("CFActEnvenomFangs"))!.Value;
            Assert.That(conditions.NeedsDisruptionCheck(foe, fangs), Is.False);
            Command(owner);
            Support.NoteHit(owner, foe, 3);
            Assert.That(conditions.NeedsDisruptionCheck(foe, fangs));
            Assert.That(conditions.NeedsDisruptionCheck(foe, song), Is.False);
            conditions.EndCondition(foe, CFConditionKind.DistractedHands);
            conditions.ApplyCondition(foe, CFConditionKind.Deafened, 1, 60f, owner, 0);
            Assert.That(conditions.NeedsDisruptionCheck(foe, fangs), Is.False);
            Assert.That(conditions.NeedsDisruptionCheck(foe, song));
            SEntMan.GetComponent<CFCombatantComponent>(foe).PrintedWill = -100;
            var effects = SEntMan.System<CFEffectSystem>();
            Assert.That(effects.ResolveTarget(song, owner, foe), Is.False);
            conditions.EndCondition(foe, CFConditionKind.Deafened);
            Assert.That(effects.ResolveTarget(song, owner, foe));
        });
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
