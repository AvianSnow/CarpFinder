using Content.IntegrationTests.Tests.CF.Combat;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Server.CF.Actions;
using Content.Server.CF.Companions;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Companions;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>The Bard's compositions besides Courageous Anthem, the muses' feats, and Speed bonuses reaching movement.</summary>
[TestFixture]
[TestOf(typeof(CFCompositionSystem))]
public sealed class CFCompositionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFCompositionTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFDevMap _map = default!;

    private CFBonusSystem Bonuses => SEntMan.System<CFBonusSystem>();

    private EntityUid Spawn(int x)
    {
        return SEntMan.SpawnAttachedTo("CFCompositionTestHero", _map.Local(x, 0));
    }

    private void Perform(EntityUid bard, string action)
    {
        var uid = SEntMan.Spawn(action, MapCoordinates.Nullspace);
        SEntMan.EventBus.RaiseLocalEvent(uid, new CFActivityInstantEvent { Performer = bard });
    }

    [Test]
    public async Task OneCompositionAtATime()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid bard = default, ally = default;
        await Server.WaitPost(() =>
        {
            bard = Spawn(0);
            ally = Spawn(2);
            Perform(bard, "CFActRallyingAnthem");
        });

        await Pair.RunSeconds(0.5f);
        int rallyingAc = 0, afterAc = 0, speed = 0, kept = 0;
        float sprint = 0;
        await Server.WaitPost(() =>
        {
            rallyingAc = Bonuses.Total(ally, CFBonusStat.ArmorClass);
            Perform(bard, "CFActTripleTime");
        });

        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            afterAc = Bonuses.Total(ally, CFBonusStat.ArmorClass);
            speed = Bonuses.Total(ally, CFBonusStat.Speed);
            kept = SEntMan.System<CFAuraSystem>().Entries(SEntMan.GetComponent<CFAuraComponent>(bard)).Count;
            sprint = SEntMan.GetComponent<MovementSpeedModifierComponent>(ally).SprintSpeedModifier;
        });

        Assert.Multiple(() =>
        {
            Assert.That(rallyingAc, Is.EqualTo(1));
            Assert.That(afterAc, Is.EqualTo(0), "Triple Time ended Rallying Anthem.");
            Assert.That(kept, Is.EqualTo(1), "Rallying Anthem's two effects left the aura, and only Triple Time's one is in it.");
            Assert.That(speed, Is.EqualTo(10));
            Assert.That(sprint, Is.GreaterThan(1.01f), "A Speed bonus makes the creature faster.");
        });
    }

    [Test]
    public async Task MusesGiveTheirFeats()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool warrior = false, enigma = false, polymath = false;
        await Server.WaitPost(() =>
        {
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            bool Gives(string muse, string feat)
            {
                var bard = Spawn(0);
                features.ApplyClassChoice(bard, Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>(muse)), 1);
                return features.HasFeat(bard, feat);
            }

            warrior = Gives("MuseWarrior", "CFMartialPerformance");
            enigma = Gives("MuseEnigma", "CFBardicLore");
            polymath = Gives("MusePolymath", "CFVersatilePerformance");
        });

        Assert.Multiple(() =>
        {
            Assert.That(warrior, Is.True);
            Assert.That(enigma, Is.True);
            Assert.That(polymath, Is.True);
        });
    }

    [Test]
    public async Task ZoophoniaTeachesSummoningAndPerformanceBasedOrders()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bard = Spawn(0);
            var boar = SEntMan.SpawnAttachedTo("CFMobBoar", _map.Local(1, 0));
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.RequestByPerformance(bard, boar), Is.False);
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(bard);
            scores.AbilityModifiers[CFAbility.Wisdom] = -100;
            scores.AbilityModifiers[CFAbility.Charisma] = 100;
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            features.ApplyClassChoice(bard, Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>("MuseZoophonia")), 1);
            Assert.That(features.HasFeat(bard, "CFZoophonicCommunication"));
            Assert.That(SEntMan.System<SharedActionsSystem>().GetActions(bard)
                .Any(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFSummonAnimal"));

            Assert.That(system.StartEmpathy(bard, boar), Is.False);
            Assert.That(system.RequestByPerformance(bard, boar));
            Assert.That(SEntMan.System<CFGOAPTribeSystem>().Ignores(boar, bard));
            Assert.That(system.Attitude(bard, boar), Is.EqualTo(CFNpcAttitude.Indifferent));
            Assert.That(system.RequestByPerformance(bard, boar), Is.False);
            Assert.That(system.AskToSeek(bard, boar), Is.False);
            var horse = SEntMan.SpawnAttachedTo("CFTrainedHorse", _map.Local(-1, 0));
            var orders = SEntMan.System<CFTrainedMountSystem>();
            Assert.That(orders.Order(bard, horse, CFAnimalOrder.Stay));
            Assert.That(orders.ObeysOrder(bard, horse, CFNpcAttitude.Hostile), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task BestialSnarlingReachesEnemiesNextToAnAnimalAndRespectsImmunity(bool useNature)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bard = Spawn(0);
            var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(bard);
            scores.AbilityModifiers[CFAbility.Wisdom] = useNature ? 100 : -100;
            scores.AbilityModifiers[CFAbility.Charisma] = useNature ? -100 : 100;
            var pet = SEntMan.SpawnAttachedTo("CFCompanionHorse", _map.Local(4, 0));
            var companion = SEntMan.GetComponent<CFCompanionComponent>(pet);
            companion.Summoner = bard;
            companion.PetId = "CFPetHorse";
            var animal = SEntMan.SpawnAttachedTo("CFMobBoar", _map.Local(1, 0));
            var foe = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(5, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(foe);
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(foe);
            var ally = Spawn(-1);
            var distant = SEntMan.SpawnAttachedTo("CFMobBoar", _map.Local(2, 0));

            var conditions = SEntMan.System<CFConditionSystem>();
            Perform(bard, "CFActBestialSnarling");
            Assert.That(conditions.Frightened(ally), Is.Zero);
            Assert.That(conditions.Frightened(distant), Is.Zero);
            Assert.That(conditions.Frightened(foe), Is.EqualTo(1));
            Assert.That(conditions.Frightened(animal), Is.EqualTo(2));
            conditions.ReduceFrightened(animal, 2);
            Perform(bard, "CFActBestialSnarling");
            Assert.That(conditions.Frightened(animal), Is.Zero);
        });
    }

    [Test]
    public async Task ZoophonicCompositionPaysOnlyTheNextCommandOncePerDay()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var bard = Spawn(0);
            var pool = SEntMan.System<CFActionPoolSystem>();
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(bard,
                Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFZoophonicComposition")));
            var song = SEntMan.Spawn("CFActRallyingAnthem", MapCoordinates.Nullspace);
            var command = SEntMan.Spawn("CFActCommandLeap", MapCoordinates.Nullspace);
            var activity = new ActionPerformedEvent(bard, null);
            Assert.That(pool.ActionCount(command, bard), Is.EqualTo(1));
            SEntMan.EventBus.RaiseLocalEvent(song, ref activity);
            Assert.That(pool.ActionCount(command, bard), Is.Zero);
            Assert.That(pool.TrySpendActions(bard, 1));
            Assert.That(pool.ActionCount(command, bard), Is.EqualTo(1), "An intervening action ends the opportunity.");

            SEntMan.EventBus.RaiseLocalEvent(song, ref activity);
            var before = pool.ReadyCount(bard);
            SEntMan.EventBus.RaiseLocalEvent(command, ref activity);
            Assert.That(pool.ReadyCount(bard), Is.EqualTo(before));
            SEntMan.EventBus.RaiseLocalEvent(song, ref activity);
            Assert.That(pool.ActionCount(command, bard), Is.EqualTo(1));

            SEntMan.System<CFDailyUseSystem>().Restore(bard);
            var hymn = SEntMan.Spawn("CFHymnOfHealing", MapCoordinates.Nullspace);
            SEntMan.EventBus.RaiseLocalEvent(hymn, ref activity);
            before = pool.ReadyCount(bard);
            Assert.That(pool.TrySpendCommand(bard));
            Assert.That(pool.ReadyCount(bard), Is.EqualTo(before));
            Assert.That(pool.TrySpendCommand(bard));
            Assert.That(pool.ReadyCount(bard), Is.EqualTo(before - 1));
        });
    }

    [Test]
    public async Task VersatilePerformanceDemoralizesWithPerformance()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int plain = 0, versatile = 0;
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var bard = Spawn(0);
            var foe = Spawn(1);
            SEntMan.GetComponent<CFCombatantComponent>(bard).TrainedSkills.Add("Performance");
            conditions.TryGetDemoralizeCheck(bard, foe, out plain, out _);
            SEntMan.GetComponent<CFCombatOptionsComponent>(bard).VersatilePerformance = true;
            conditions.TryGetDemoralizeCheck(bard, foe, out versatile, out _);
        });

        Assert.That(versatile, Is.GreaterThan(plain), "Trained Performance beats untrained Intimidation.");
    }

    [Test]
    public async Task HymnOfHealingIsShortAndLoremastersEtudeIsAReaction()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        float sustain = 0;
        bool etude = false;
        await Server.WaitPost(() =>
        {
            var hymn = SEntMan.Spawn("CFHymnOfHealing", MapCoordinates.Nullspace);
            sustain = SEntMan.GetComponent<CFSpellComponent>(hymn).SustainSeconds;

            var bard = Spawn(0);
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFLoremastersEtude"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(bard, feat);
            etude = SEntMan.GetComponent<CFReactionsComponent>(bard).Known.Any(k => k.Reaction.FocusPoints == 1 && k.Reaction.Rerolls);
        });

        Assert.Multiple(() =>
        {
            Assert.That(sustain, Is.EqualTo(24f));
            Assert.That(etude, Is.True);
        });
    }
}
