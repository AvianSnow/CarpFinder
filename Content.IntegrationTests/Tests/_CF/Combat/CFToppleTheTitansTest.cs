using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
[TestOf(typeof(CFManeuverSystem))]
public sealed class CFToppleTheTitansTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFToppleTestHero
  components:
  - type: CFCombatant
    level: 4
    maxHp: 200
    currentHp: 200
    printedReflex: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 10
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFToppleTestHero
  id: CFToppleTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;
    private EntityUid _hero;
    private Entity<ActionComponent> _action;
    private CFManeuverSystem Maneuvers => SEntMan.System<CFManeuverSystem>();
    private CFActionPoolSystem Pool => SEntMan.System<CFActionPoolSystem>();
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFCombatantComponent Stats(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);

    private async Task SetupHero(Box2i? footprint = null)
    {
        _map = await CFDevMap.Load(Pair, footprint ?? new Box2i(-1, -1, 7, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            _hero = SEntMan.SpawnAttachedTo("CFToppleTestHero", _map.Local(0, 0));
            Stats(_hero).PrintedSkills["Athletics"] = 60;
            var feat = Server.ProtoMan.Index<CFFeatPrototype>("CFToppleTheTitans");
            Assert.That(feat.FitsClass("Exemplar", 3), Is.False);
            Assert.That(feat.FitsClass("Exemplar", 4), Is.True);
            Assert.That(feat.Rarity, Is.EqualTo(CFRarity.Uncommon));
            Assert.That(feat.PendingAction, Is.False);
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(_hero, feat);
            _action = Actions.GetActions(_hero).Single(a =>
                SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActToppleTheTitans");
            Assert.That(Pool.ActionCount(_action.Owner), Is.EqualTo(1));
            Assert.That(CanTopple(), Is.False);
        });
    }

    private EntityUid Foe(int x, int y, CFSize size = CFSize.Medium)
    {
        var target = SEntMan.SpawnAttachedTo("CFToppleTestFoe", _map.Local(x, y));
        Stats(target).Size = size;
        return target;
    }

    private bool CanTopple()
    {
        var attempt = new ActionAttemptEvent(_hero, null);
        SEntMan.EventBus.RaiseLocalEvent(_action, ref attempt);
        return !attempt.Cancelled && !Actions.IsCooldownActive(_action.Comp);
    }

    private bool Perform()
    {
        var ev = new CFActivityInstantEvent();
        Actions.PerformAction(_hero, _action, ev);
        return ev.Handled;
    }

    [Test]
    public async Task ReusesTheOriginalRollAgainstSeparateReflexDcsWithoutAnotherAttackPenalty()
    {
        await SetupHero();
        await Server.WaitAssertion(() =>
        {
            var titan = Foe(1, 0, CFSize.Large);
            var success = Foe(1, 1);
            var failure = Foe(1, -1);
            var hard = Foe(2, 1);
            var edge = Foe(3, 0);
            var far = Foe(5, 0);
            var ally = SEntMan.SpawnAttachedTo("CFToppleTestHero", _map.Local(0, 1));
            Assert.That(SEntMan.System<CFFactionSystem>().CanHarm(_hero, ally), Is.False);

            var hands = SEntMan.System<SharedHandsSystem>();
            foreach (var id in new[] { "CFSickle", "CFDagger" })
            {
                var item = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
                Assert.That(hands.TryPickupAnyHand(_hero, item, checkActionBlocker: false), Is.True);
            }
            Assert.That(hands.CountFreeHands(_hero), Is.Zero);
            var before = Pool.ReadyCount(_hero);
            Assert.That(Maneuvers.TryUse(_hero, CFBasicAction.Trip, titan), Is.True);
            Assert.That(Conditions.IsProne(titan), Is.True);
            Assert.That(CanTopple(), Is.True);
            var roll = SEntMan.GetComponent<CFTopplePendingComponent>(_hero);
            Assert.That(roll.Target, Is.EqualTo(titan));
            Assert.That(roll.D20, Is.InRange(1, 20));
            Assert.That(roll.Total, Is.EqualTo(roll.D20 + 60));
            // Put two DCs exactly on either side of the success boundary, including natural 1 and 20.
            var threshold = roll.Total + (roll.D20 switch { 1 => -10, 20 => 9, _ => 0 });
            Stats(success).PrintedReflex = threshold - 10;
            Stats(failure).PrintedReflex = threshold - 9;
            Stats(hard).PrintedReflex = 500;
            Stats(_hero).PrintedSkills["Athletics"] = -500;
            var hp = Stats(titan).CurrentHp;
            // The fall already happened. Moving the body must not move the quake.
            SEntMan.System<SharedTransformSystem>().SetCoordinates(titan, _map.Local(6, 0));
            Assert.That(Perform(), Is.True);
            Assert.That(Conditions.IsProne(success), Is.True);
            Assert.That(Conditions.IsProne(failure), Is.False);
            Assert.That(Conditions.IsProne(hard), Is.False);
            Assert.That(Conditions.IsProne(_hero), Is.False, "A critical failure cannot trip the Exemplar.");
            Assert.That(Conditions.IsProne(edge), Is.True, "The quake starts at the fallen enemy.");
            Assert.That(Conditions.IsProne(far), Is.False);
            Assert.That(Conditions.IsProne(ally), Is.False);
            Assert.That(Stats(titan).CurrentHp, Is.EqualTo(hp), "The triggering enemy is not hit twice.");
            Assert.That(Pool.ReadyCount(_hero), Is.EqualTo(before - 2));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(_hero).MapAttacks, Is.EqualTo(1));
            Assert.That(Actions.IsCooldownActive(_action.Comp), Is.True);
            Assert.That(_action.Comp.UseDelay, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(CanTopple(), Is.False);
            Stats(_hero).PrintedSkills["Athletics"] = 60;
            var second = Foe(-1, 0, CFSize.Large);
            Assert.That(Maneuvers.TryUse(_hero, CFBasicAction.Trip, second), Is.True);
            Assert.That(SEntMan.HasComponent<CFTopplePendingComponent>(_hero), Is.False);
            Assert.That(Perform(), Is.False, "A new Trip cannot bypass the one-minute frequency.");
        });
    }

    [Test]
    public async Task EmanationReachesDiagonalTilesButStopsAtWallsAndTheThirdTile()
    {
        await SetupHero(new Box2i(-2, 0, 4, 3));
        await Server.WaitAssertion(() =>
        {
            var titan = Foe(1, 0, CFSize.Large);
            var diagonal = Foe(-1, 2);
            var outside = Foe(-2, 1);
            var blocked = Foe(3, 0);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(2, 0));
            Assert.That(Maneuvers.TryUse(_hero, CFBasicAction.Trip, titan));
            Assert.That(Perform());
            Assert.That(Conditions.IsProne(diagonal), Is.True);
            Assert.That(Conditions.IsProne(outside), Is.False);
            Assert.That(Conditions.IsProne(blocked), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RequiresASuccessfulTripAgainstALargerCreature(bool sameSize)
    {
        await SetupHero();
        await Server.WaitAssertion(() =>
        {
            var target = Foe(1, 0, sameSize ? CFSize.Medium : CFSize.Large);
            if (!sameSize)
                Stats(_hero).PrintedSkills["Athletics"] = -60;
            Assert.That(Maneuvers.TryUse(_hero, CFBasicAction.Trip, target), Is.EqualTo(sameSize));
            Assert.That(CanTopple(), Is.False);
            Assert.That(Actions.IsCooldownActive(_action.Comp), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ExpirationOrAnotherPaidActionCancelsTheOpportunity(bool expired)
    {
        await SetupHero();
        await Server.WaitAssertion(() =>
        {
            var titan = Foe(1, 0, CFSize.Large);
            var neighbor = Foe(2, 0);
            Assert.That(Maneuvers.TryUse(_hero, CFBasicAction.Trip, titan), Is.True);
            Assert.That(CanTopple(), Is.True);
            if (expired)
                SEntMan.GetComponent<CFTopplePendingComponent>(_hero).Expires =
                    Server.ResolveDependency<IGameTiming>().CurTime - TimeSpan.FromSeconds(1);
            else
                Assert.That(Pool.TrySpendActions(_hero, 1), Is.True);
            var before = Pool.ReadyCount(_hero);
            Assert.That(CanTopple(), Is.False);
            Assert.That(Perform(), Is.False, "A stale request must also be rejected at execution.");
            Assert.That(Conditions.IsProne(neighbor), Is.False);
            Assert.That(Pool.ReadyCount(_hero), Is.EqualTo(before));
            Assert.That(Actions.IsCooldownActive(_action.Comp), Is.False);
        });
    }
}
