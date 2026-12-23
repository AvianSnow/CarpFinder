using System;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
[TestOf(typeof(CFHauntingSystem))]
public sealed class CFHauntingTest : GameTest
{
    private static readonly Box2i Footprint = new(-2, -1, 8, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task MoanChecksEveryLivingListenerAndOnlySuccessProtectsAgainstThatGhost()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var ghost = SEntMan.SpawnAttachedTo("CFMobGhostCommoner", map.Local(0, 0));
            var other = SEntMan.SpawnAttachedTo("CFMobGhostCommoner", map.Local(-1, 0));
            var brave = SEntMan.SpawnAttachedTo("CFMobGiantRat", map.Local(1, 0));
            var timid = SEntMan.SpawnAttachedTo("CFMobGiantRat", map.Local(2, 0));
            var far = SEntMan.SpawnAttachedTo("CFMobGiantRat", map.Local(7, 0));
            SEntMan.GetComponent<CFCombatantComponent>(brave).PrintedWill = 80;
            SEntMan.GetComponent<CFCombatantComponent>(timid).PrintedWill = -80;

            var haunting = SEntMan.System<CFHauntingSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            Entity<CFHauntingComponent> spirit = (ghost, SEntMan.GetComponent<CFHauntingComponent>(ghost));
            Assert.That(haunting.CanHear(spirit, other), Is.False);
            Assert.That(haunting.CanHear(spirit, far), Is.False);
            Assert.That(haunting.Moan(spirit));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(ghost).Stamina, Is.EqualTo(2));
            Assert.That(conditions.Frightened(timid), Is.InRange(2, 3));
            Assert.That(conditions.Frightened(brave), Is.Zero);
            Assert.That(haunting.CanHear(spirit, timid));
            Assert.That(haunting.CanHear(spirit, brave), Is.False);
            Assert.That(haunting.CanHear((other, SEntMan.GetComponent<CFHauntingComponent>(other)), brave));
            spirit.Comp.ImmuneUntil[brave] = TimeSpan.Zero;
            Assert.That(haunting.CanHear(spirit, brave));
        });
    }

    [Test]
    public async Task SiteBoundAllowsExactly120Feet()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFMobGhostCommoner", map.Local(0, 0));
            Entity<CFHauntingComponent> ghost = (uid, SEntMan.GetComponent<CFHauntingComponent>(uid));
            var transform = SEntMan.System<SharedTransformSystem>();
            var haunting = SEntMan.System<CFHauntingSystem>();
            var boundary = ghost.Comp.Home.Offset(new System.Numerics.Vector2(24, 0));
            transform.SetCoordinates(uid, boundary);
            haunting.CheckSite(ghost);
            Assert.That(transform.GetMapCoordinates(uid), Is.EqualTo(transform.ToMapCoordinates(boundary)));
            transform.SetCoordinates(uid, boundary.Offset(new System.Numerics.Vector2(1, 0)));
            haunting.CheckSite(ghost);
            Assert.That(transform.GetMapCoordinates(uid), Is.EqualTo(transform.ToMapCoordinates(ghost.Comp.Home)));
        });
    }

    [Test]
    public async Task GhostResistsOrdinaryAttacksAndReformsAtItsOriginalSite()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid original = default;
        EntityUid marker = default;
        await Server.WaitAssertion(() =>
        {
            original = SEntMan.SpawnAttachedTo("CFMobGhostCommoner", map.Local(0, 0));
            var spirit = SEntMan.GetComponent<CFHauntingComponent>(original);
            var effects = SEntMan.System<CFBonusSystem>();
            Assert.That(effects.ModifyDamage(original, "Piercing", 12), Is.EqualTo(2));
            Assert.That(effects.ModifyDamage(original, "Piercing", 12, magical: true), Is.EqualTo(7));
            Assert.That(effects.ModifyDamage(original, "Spirit", 12), Is.EqualTo(12));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(original, map.Local(4, 0));
            SEntMan.System<CFEffectSystem>().DealDamage(original, original, 40, "Force", critical: false);
            Assert.That(spirit.ReturnMarker, Is.Not.Null);
            marker = spirit.ReturnMarker!.Value;
            var pending = SEntMan.GetComponent<CFGhostReturnComponent>(marker);
            Assert.That(pending.Due, Is.GreaterThan(TimeSpan.FromHours(1)));
            pending.Due = TimeSpan.Zero;
        });

        await Pair.RunTicksSync(24);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(marker), Is.False);
            Assert.That(SEntMan.EntityExists(original), Is.False);
            var transform = SEntMan.System<SharedTransformSystem>();
            var query = SEntMan.EntityQueryEnumerator<CFHauntingComponent>();
            var found = false;
            while (query.MoveNext(out var uid, out var spirit))
            {
                if (transform.ToMapCoordinates(spirit.Home) != transform.ToMapCoordinates(map.Local(0, 0)))
                    continue;
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp, Is.EqualTo(30));
                found = true;
            }
            Assert.That(found);
        });
    }
}
