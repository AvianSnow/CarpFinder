using System.Linq;
using System;
using System.Numerics;
using Content.Server.CF.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.CF.Combat;

public sealed partial class CFLeadingDanceTest
{
    private Vector2 Position(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);

    private void Choose(int x, int y)
    {
        var action = Actions.GetActions(_user).Single(a => a.Owner == Offer.Action);
        Actions.PerformAction(_user, action, new CFLeadingDanceDestinationEvent { Target = _map.Local(x, y) });
    }

    [TestCase(CFDegree.Success, 1)]
    [TestCase(CFDegree.CriticalSuccess, 2)]
    public async Task PaidMoveTranslatesBothOnce(CFDegree degree, int tiles)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Resolve(degree);
            var origin = Position(_user);
            var separation = Position(_foe) - origin;
            var stamina = Pool.Stamina;
            var attacks = Pool.MapAttacks;
            Choose(4, 0);
            var end = Position(_user);
            Assert.That(Vector2.Distance(origin, end), Is.EqualTo(tiles).Within(0.01f));
            Assert.That(Vector2.Distance(Position(_foe) - end, separation), Is.LessThan(0.01f));
            Assert.That(Conditions.Ensure(_foe).ForcedMovementUntil, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(Offer.Feet, Is.Zero);
            Choose(0, 0);
            Assert.That(Position(_user), Is.EqualTo(end));
            Assert.That(Pool.Stamina, Is.EqualTo(stamina));
            Assert.That(Pool.MapAttacks, Is.EqualTo(attacks));
        });
    }

    [Test]
    public async Task EitherLaneCanBlockAndCriticalMoveStopsAtLastClearSquare()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Resolve(CFDegree.CriticalSuccess);
            var origin = Position(_user);
            var start = Position(_foe);
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(1, 1));
            Choose(0, 1);
            Assert.That(Offer.Feet, Is.EqualTo(10));
            SEntMan.SpawnAttachedTo("CFLeadingDanceTestHero", _map.Local(0, -1));
            Choose(0, -1);
            Assert.That(Offer.Feet, Is.EqualTo(10));
            Assert.That(Position(_user), Is.EqualTo(origin));
            Assert.That(Position(_foe), Is.EqualTo(start));
            SEntMan.SpawnAttachedTo("CFWallWooden", _map.Local(3, 0));
            Choose(4, 0);
            Assert.That(Vector2.Distance(Position(_user), origin), Is.EqualTo(1f).Within(0.01f));
            Assert.That(Vector2.Distance(Position(_foe), start), Is.EqualTo(1f).Within(0.01f));
        });
    }

    private CFCombatOptionsComponent Watch(EntityUid uid)
    {
        var options = SEntMan.GetComponent<CFCombatOptionsComponent>(uid);
        options.ReactiveStrike = true;
        SEntMan.System<CFFlankingSystem>().RefreshReach(uid);
        return options;
    }

    [TestCase(CFDegree.Success)]
    [TestCase(CFDegree.Failure)]
    public async Task OnlySuccessfulDanceExemptsPartnerFromMovementReactions(CFDegree degree)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var partner = Watch(_foe);
            var enemy = Watch(SEntMan.SpawnAttachedTo("CFLeadingDanceTestEnemy", _map.Local(0, 1)));
            var ally = Watch(SEntMan.SpawnAttachedTo("CFLeadingDanceTestHero", _map.Local(2, 0)));
            Resolve(degree);
            var start = Position(_foe);
            var origin = Position(_user);
            Choose(-1, 0);
            Assert.That(Vector2.Distance(Position(_user), origin), Is.EqualTo(1f).Within(0.01f));
            Assert.That(Position(_foe) != start, Is.EqualTo(degree.IsSuccess()));
            Assert.That(CFReactions.CanSpend(partner, CFReactions.Strike), Is.EqualTo(degree.IsSuccess()));
            Assert.That(CFReactions.CanSpend(enemy, CFReactions.Strike), Is.False);
            Assert.That(CFReactions.CanSpend(ally, CFReactions.Strike), Is.True);
        });
    }

    [Test]
    public async Task DeclineAndBladeBrakeConsumeTheChoiceWithoutMoving()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            var start = Position(_foe);
            var origin = Position(_user);
            Resolve(CFDegree.Failure);
            Choose(0, 0);
            Assert.That(Offer.Feet, Is.Zero);
            var weapon = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(1, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_foe, weapon, checkActionBlocker: false), Is.True);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(_foe);
            options.BladeBrake = true;
            Resolve(CFDegree.Success);
            Choose(0, 1);
            Assert.That(Offer.Feet, Is.Zero);
            Assert.That(CFReactions.CanSpend(options, CFReactions.Granted), Is.False);
            Assert.That(Position(_foe), Is.EqualTo(start));
            Assert.That(Position(_user), Is.EqualTo(origin));
        });
    }

    [TestCase("source")]
    [TestCase("rebuild")]
    [TestCase("movement")]
    [TestCase("expiry")]
    public async Task StaleDestinationDisappears(string reason)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Spawn();
            Resolve(CFDegree.Success);
            Assert.That(Offer.Feet, Is.EqualTo(5));
            if (reason == "source")
                Actions.RemoveAction(_action.Owner);
            if (reason == "movement")
                SEntMan.System<SharedTransformSystem>().SetCoordinates(_foe, _map.Local(3, 0));
            if (reason == "rebuild")
                SEntMan.System<CFCharacterFeatureSystem>().ReconcileBuild(_user, null, null, null, [], false, []);
        });
        await Pair.RunSeconds(reason == "expiry" ? 6.3f : 0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFLeadingDanceOfferComponent>(_user), Is.False);
            Assert.That(Actions.GetActions(_user).Any(a => SEntMan.HasComponent<CFLeadingDanceDestinationComponent>(a.Owner)), Is.False);
        });
    }
}
