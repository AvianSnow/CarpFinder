using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Recall;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFIdentificationTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    [TestCase(CFDegree.CriticalFailure, false, false)]
    [TestCase(CFDegree.Failure, false, false)]
    [TestCase(CFDegree.Success, true, false)]
    [TestCase(CFDegree.CriticalSuccess, true, true)]
    public async Task RecallShowsInnateWeaknessesAndIdentifiesImmunitiesOnACrit(CFDegree degree, bool weak, bool immune)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var zombie = SEntMan.SpawnAttachedTo("CFMobZombieShambler", map.Local(0, 0));
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddResistance(zombie, "Fire", 12, true, 6);
            Assert.That(bonuses.ModifyDamage(zombie, "Slashing", 1), Is.EqualTo(6));
            Assert.That(bonuses.ModifyDamage(zombie, "Fire", 1), Is.EqualTo(13));
            var level = SEntMan.GetComponent<CFCombatantComponent>(zombie).Level;
            var text = SEntMan.System<CFManeuverSystem>().RecallText(zombie, level, degree);
            Assert.That(text.Contains("slashing 5"), Is.EqualTo(weak), text);
            Assert.That(text.Contains("vitality 5"), Is.EqualTo(weak), text);
            Assert.That(text.Contains("poison"), Is.EqualTo(immune), text);
            Assert.That(text, Does.Not.Contain("9999").And.Not.Contain("fire"));
        });
    }

    [Test]
    public async Task RecallReportSortsDefensesByKind()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var zombie = SEntMan.SpawnAttachedTo("CFMobZombieShambler", map.Local(0, 0));
            var maneuvers = SEntMan.System<CFManeuverSystem>();
            var level = SEntMan.GetComponent<CFCombatantComponent>(zombie).Level;

            var success = maneuvers.RecallReport(zombie, level, CFDegree.Success).Facts.Single();
            Assert.That(success.ExactLevel, Is.False);
            Assert.That(success.ArmorClass, Is.Null);
            Assert.That(success.Defenses.Select(d => (d.Kind, d.DamageType, d.Amount)), Is.EquivalentTo(new[]
            {
                (CFRecallDefenseKind.Weakness, "Slashing", 5),
                (CFRecallDefenseKind.Weakness, "Vitality", 5),
            }));

            var critical = maneuvers.RecallReport(zombie, level, CFDegree.CriticalSuccess).Facts.Single();
            Assert.That(critical.ExactLevel);
            Assert.That(critical.ArmorClass, Is.Not.Null);
            Assert.That(critical.Defenses.Any(d => d.Kind == CFRecallDefenseKind.Immunity
                                                   && d.DamageType == "Poison" && d.Amount == 0));

            var failure = maneuvers.RecallReport(zombie, level, CFDegree.Failure);
            Assert.That(failure.Failed);
            Assert.That(failure.Facts, Is.Empty);
            Assert.That(maneuvers.RecallReport(zombie, level, CFDegree.CriticalFailure).Facts.Single().Defenses, Is.Empty);
        });
    }

    [Test]
    public async Task SheetIncludesTemporaryResistanceAndDamageImmunity()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var zombie = SEntMan.SpawnAttachedTo("CFMobZombieShambler", map.Local(0, 0));
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddResistance(zombie, "Fire", 8, false, 60);
            var sheet = bonuses.DescribeSheetDefenses(zombie);
            Assert.That(sheet, Does.Contain("fire 8").And.Contain("bleed").And.Not.Contain("9999"));
            Assert.That(sheet.ToLowerInvariant().Split("poison").Length, Is.EqualTo(2),
                "A trait and damage immunity with the same name should display once.");
            Assert.That(bonuses.DescribeDefenses(zombie, true), Does.Not.Contain("fire 8"));
        });
    }

    [Test]
    public async Task ShadowsReportTheirExceptions()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var shadow = SEntMan.SpawnAttachedTo("CFMobShadow", map.Local(0, 0));
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.DescribeDefenses(shadow), Is.Empty);
            var report = bonuses.DescribeDefenses(shadow, includeResistances: true);
            Assert.That(report, Does.Contain("all damage except force, spirit, vitality 5"));
            Assert.That(bonuses.ModifyDamage(shadow, "Vitality", 10), Is.EqualTo(10));
            Assert.That(bonuses.ModifyDamage(shadow, "Fire", 10), Is.Zero);
            Assert.That(bonuses.ModifyDamage(shadow, "Fire", 10, magical: true), Is.EqualTo(5));
            Assert.That(bonuses.ModifyDamage(shadow, "Force", 10), Is.EqualTo(10));
            Assert.That(bonuses.ModifyDamage(shadow, "Spirit", 10), Is.EqualTo(10));
            var attacker = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            var lights = SEntMan.System<Content.Shared.CF.Lighting.CFLightSystem>();
            var magic = SEntMan.System<Content.Shared.CF.Magic.CFMagicSenseSystem>();
            Assert.That(bonuses.LightMakesStrikeMagical(shadow, attacker, attacker), Is.False);
            magic.CastLight(attacker, attacker, 1);
            lights.Forget();
            Assert.That(bonuses.LightMakesStrikeMagical(shadow, attacker, attacker));
            Assert.That(bonuses.LightMakesStrikeMagical(attacker, attacker, attacker), Is.False);
            magic.CastLight(attacker, attacker, 1);
            lights.Forget();
            Assert.That(bonuses.LightMakesStrikeMagical(shadow, attacker, attacker), Is.False);
        });
    }
}
