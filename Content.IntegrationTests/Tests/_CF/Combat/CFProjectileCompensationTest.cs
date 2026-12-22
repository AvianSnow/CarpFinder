using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Server.Movement.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Combat;

public sealed class CFProjectileCompensationTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("CFLongbow", "CFArrow")]
    [TestCase("CFCrossbow", "CFBolt")]
    [TestCase("CFFlintlockPistol", "CFFirearmRound")]
    [TestCase("CFSling", "CFArrow")]
    public async Task LiveShotCountsOneStrikeAcrossPhysicsSteps(string weaponId, string ammoId)
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, 0, 4, 2), avoidStructures: true);
        EntityUid shooter = default, target = default, arrow = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.CfgMan.GetCVar(CFCVars.ProjectileCompensation), Is.True);
            shooter = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(-1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, shooter);
            SEntMan.EnsureComponent<CFCombatantComponent>(shooter);
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(shooter);
            // A full stamina pool clears the multiple attack counter every tick.
            SEntMan.EnsureComponent<CFActionPoolComponent>(shooter).Stamina = 1f;
            target = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(2, 0));
            SEntMan.EnsureComponent<CFCombatantComponent>(target);
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(target);
            SEntMan.EnsureComponent<CFFactionComponent>(target).Faction = "Monster";
            var weapon = SEntMan.SpawnAttachedTo(weaponId, arena.Local(-1, 0));
            arrow = SEntMan.SpawnAttachedTo(ammoId, arena.Local(0, 0));
            SEntMan.System<GunSystem>().ShootProjectile(arrow, Vector2.UnitX, Vector2.Zero, weapon, shooter);
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(arrow).EmbeddedIntoUid, Is.EqualTo(target));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(shooter).MapAttacks, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task SweepsUseServerHistoryAndRespectCover()
    {
        var arena = await CFDevMap.Load(Pair, new Box2i(-1, 0, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var shooter = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(-1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, shooter);
            var weapon = SEntMan.SpawnAttachedTo("CFLongbow", arena.Local(-1, 0));
            var target = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(2, 0));
            var system = SEntMan.System<CFProjectileCompensationSystem>();
            var xform = SEntMan.System<SharedTransformSystem>();
            var now = Server.ResolveDependency<IGameTiming>().CurTime;

            EntityUid Shoot()
            {
                var arrow = SEntMan.SpawnAttachedTo("CFArrow", arena.Local(0, 0));
                SEntMan.System<GunSystem>().ShootProjectile(arrow, Vector2.UnitX, Vector2.Zero, weapon, shooter);
                // Supply the endpoints of a step that passed completely through the target.
                xform.SetCoordinates(arrow, arena.Local(3, 0));
                return arrow;
            }

            void Check(short ping, bool hit, string reason)
            {
                var arrow = Shoot();
                system.Advance(arrow, ping);
                var projectile = SEntMan.GetComponent<ProjectileComponent>(arrow);
                Assert.That(projectile.ProjectileSpent, Is.EqualTo(hit), reason);
                if (hit)
                {
                    Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(arrow).EmbeddedIntoUid,
                        Is.EqualTo(target), reason);
                    system.Advance(arrow, ping);
                    Assert.That(projectile.ProjectileSpent, Is.True);
                }
                SEntMan.DeleteEntity(arrow);
            }

            Server.CfgMan.SetCVar(CFCVars.ProjectileCompensation, false);
            Check(0, false, "disabled");
            Server.CfgMan.SetCVar(CFCVars.ProjectileCompensation, true);
            Check(0, true, "between endpoints");
            xform.SetCoordinates(target, arena.Local(2, 1));
            var history = SEntMan.GetComponent<LagCompensationComponent>(target).Positions;
            history.Clear();
            history.Enqueue((now - TimeSpan.FromMilliseconds(140), arena.Local(2, 0), Angle.Zero));
            history.Enqueue((now, arena.Local(2, 1), Angle.Zero));
            Check(0, false, "current position misses");
            Check(100, true, "historical position intersects");
            var wall = SEntMan.SpawnAttachedTo("WallSolid", arena.Local(1, 0));
            Check(100, false, "cover before historical contact");
            SEntMan.DeleteEntity(wall);
            xform.SetCoordinates(target, arena.Local(2, 0).Offset(new Vector2(0, 1.75f)));
            Check(100, false, "discontinuous movement exceeds the rewind limit");
            xform.SetCoordinates(target, arena.Local(2, 0));
            var closer = SEntMan.SpawnAttachedTo("MobHuman", arena.Local(1, 0));
            var intercepted = Shoot();
            system.Advance(intercepted, 0);
            Assert.That(SEntMan.GetComponent<EmbeddableProjectileComponent>(intercepted).EmbeddedIntoUid,
                Is.EqualTo(closer), "first target intercepts the shot");
            SEntMan.DeleteEntity(intercepted);
            var inFlight = Shoot();
            Server.CfgMan.SetCVar(CFCVars.ProjectileCompensation, false);
            system.Advance(inFlight, 100);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(inFlight).ProjectileSpent, Is.False);
            SEntMan.DeleteEntity(inFlight);
            Server.CfgMan.SetCVar(CFCVars.ProjectileCompensation, true);
        });
    }
}
