using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Character;
using Content.Shared.CF.Templates;

namespace Content.IntegrationTests.Tests.CF.Templates;

/// <summary>The arithmetic of monster templates, with no game running.</summary>
[TestFixture]
public sealed class CFTemplateRulesTest
{
    [TestCase(-1, 2)]
    [TestCase(0, 2)]
    [TestCase(1, 1)]
    [TestCase(5, 1)]
    public void EliteStep(int level, int step)
    {
        Assert.That(CFTemplateRules.LevelStep(CFTemplateAdjustment.Elite, level), Is.EqualTo(step));
    }

    [TestCase(1, -2)]
    [TestCase(2, -1)]
    [TestCase(0, -1)]
    public void WeakStep(int level, int step)
    {
        Assert.That(CFTemplateRules.LevelStep(CFTemplateAdjustment.Weak, level), Is.EqualTo(step));
    }

    [Test]
    public void NoAdjustmentNoStep()
    {
        Assert.That(CFTemplateRules.LevelStep(CFTemplateAdjustment.None, 3), Is.EqualTo(0));
    }

    [TestCase(1, 10)]
    [TestCase(4, 15)]
    [TestCase(19, 20)]
    [TestCase(20, 30)]
    public void EliteHp(int level, int hp)
    {
        Assert.That(CFTemplateRules.HitPoints(CFTemplateAdjustment.Elite, level), Is.EqualTo(hp));
    }

    [TestCase(2, -10)]
    [TestCase(5, -15)]
    [TestCase(20, -20)]
    [TestCase(21, -30)]
    public void WeakHp(int level, int hp)
    {
        Assert.That(CFTemplateRules.HitPoints(CFTemplateAdjustment.Weak, level), Is.EqualTo(hp));
    }

    [TestCase(3, 3)]
    [TestCase(4, 5)]
    [TestCase(8, 5)]
    [TestCase(9, 10)]
    [TestCase(13, 10)]
    [TestCase(14, 15)]
    public void GhostTable(int level, int amount)
    {
        Assert.That(CFTemplateRules.GhostTable(level), Is.EqualTo(amount));
    }

    [Test]
    public void EliteAndWeakGoLastWhateverTheOrder()
    {
        var keys = new List<(string Id, CFTemplateAdjustment Kind, int Priority)>
        {
            ("Elite", CFTemplateAdjustment.Elite, 0),
            ("Fire", CFTemplateAdjustment.None, 10),
            ("Zombie", CFTemplateAdjustment.None, 0),
        };

        var ordered = keys
            .OrderBy(k => CFTemplateRules.OrderKey(k.Kind, k.Priority, k.Id))
            .Select(k => k.Id)
            .ToList();

        Assert.That(ordered, Is.EqualTo(new[] { "Zombie", "Fire", "Elite" }));
    }

    [Test]
    public void TiesGoByName()
    {
        Assert.That(CFTemplateRules.OrderKey(CFTemplateAdjustment.None, 0, "Air"),
            Is.LessThan(CFTemplateRules.OrderKey(CFTemplateAdjustment.None, 0, "Water")));
    }

    [Test]
    public void AWeakLevelOneCostsAsLevelMinusOne()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFEncounterRules.Cost(1, 1, weak: true), Is.EqualTo(CFExperienceAwards.CreatureXp(-2)));
            Assert.That(CFEncounterRules.Cost(3, 1, weak: true), Is.EqualTo(CFExperienceAwards.CreatureXp(1)));
            Assert.That(CFEncounterRules.TryCost(1, 1, true, out var xp) ? xp : 0, Is.EqualTo(CFExperienceAwards.CreatureXp(-2)));
        });
    }
}
