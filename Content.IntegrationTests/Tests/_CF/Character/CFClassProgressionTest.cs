using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFCharacterFeatureSystem))]
public sealed class CFClassProgressionTest : GameTest
{
    private static readonly ProtoId<CFClassChoicePrototype> DoctrineCloisteredId = "DoctrineCloistered";
    private static readonly ProtoId<CFClassChoicePrototype> DoctrineWarpriestId = "DoctrineWarpriest";

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();
    private CFWeaponSystem Weapons => SEntMan.System<CFWeaponSystem>();

    private EntityUid Hero(CFDevMap map, string cls)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero).ClassId = cls;
        SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero);
        return hero;
    }

    private CFCombatantComponent Progress(EntityUid hero, int level)
    {
        var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
        combat.Level = level;
        var cls = Server.ProtoMan.Index<CFClassPrototype>(combat.ClassId!);
        foreach (var feature in cls.Features.Where(f => f.Level >= 7 && f.Level <= level))
            Features.Apply(hero, feature.Grants, $"class:{cls.ID}:{feature.Level}:{feature.Name}");
        return combat;
    }

    [Test]
    public async Task SpellcastingAndSavesRespectTheClassAndLevel()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2));
        await Server.WaitAssertion(() =>
        {
            var bonuses = SEntMan.System<CFBonusSystem>();
            var wizard = Hero(map, "Wizard");
            var magus = Hero(map, "Magus");
            Assert.That(CFDefense.SpellRank(Progress(wizard, 6)), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFDefense.SpellRank(Progress(wizard, 7)), Is.EqualTo(CFProficiencyRank.Expert));
            Assert.That(CFDefense.SpellRank(Progress(magus, 8)), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFDefense.SpellRank(Progress(magus, 9)), Is.EqualTo(CFProficiencyRank.Expert));
            Progress(magus, 10);
            Assert.That(SEntMan.GetComponent<CFBonusesComponent>(magus).SaveUpgrades.Count, Is.EqualTo(1));
            Assert.That(bonuses.UpgradeSave(magus, CFDefenseType.Will, CFDegree.Success, null),
                Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(bonuses.UpgradeSave(magus, CFDefenseType.Fortitude, CFDegree.Success, null),
                Is.EqualTo(CFDegree.Success));
            var rogue = Hero(map, "Rogue");
            var combat = Progress(rogue, 9);
            Assert.That(CFDefense.SaveRank(Server.ProtoMan, combat, "Fortitude"), Is.EqualTo(CFProficiencyRank.Expert));
            Assert.That(bonuses.UpgradeSave(rogue, CFDefenseType.Fortitude, CFDegree.Success, null),
                Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(CFDefense.SaveRank(Server.ProtoMan, combat, "Reflex"), Is.EqualTo(CFProficiencyRank.Master));
        });
    }

    [Test]
    public async Task SpecializationUsesRealWeaponProficiencyAndKeepsSpiritDamageSeparate()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2));
        await Server.WaitAssertion(() =>
        {
            var item = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(1, 0));
            Assert.That(Weapons.TryStats(item, out var sword));
            var hero = Hero(map, "Fighter");
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(Weapons.SpecializationDamage(Progress(hero, 6), options, sword), Is.EqualTo((0, 0)));
            Assert.That(Weapons.SpecializationDamage(Progress(hero, 7), options, sword), Is.EqualTo((2, 0)));
            Features.RaiseProficiency(hero, "Sword", CFProficiencyRank.Master);
            Assert.That(Weapons.SpecializationDamage(Progress(hero, 9), options, sword), Is.EqualTo((3, 0)));

            var exemplar = Hero(map, "Exemplar");
            var divine = SEntMan.GetComponent<CFCombatOptionsComponent>(exemplar);
            Assert.That(Weapons.SpecializationDamage(Progress(exemplar, 7), divine, sword), Is.EqualTo((0, 0)));
            Features.RaiseProficiency(exemplar, "MartialWeapons", CFProficiencyRank.Expert);
            Assert.That(Weapons.SpecializationDamage(Progress(exemplar, 7), divine, sword), Is.EqualTo((0, 2)));

            var smith = Hero(map, "Runesmith");
            var runic = SEntMan.GetComponent<CFCombatOptionsComponent>(smith);
            var combat = Progress(smith, 7);
            Assert.That(Weapons.SpecializationDamage(combat, runic, sword), Is.EqualTo((0, 0)));
            Assert.That(Weapons.SpecializationDamage(combat, runic, sword with { Striking = 1 }), Is.EqualTo((2, 0)));
        });
    }

    [Test]
    public async Task ClericDoctrinesGrantDifferentTrainingAtSeven()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2));
        await Server.WaitAssertion(() =>
        {
            var caster = Hero(map, "Cleric");
            var priest = Hero(map, "Cleric");
            var war = Progress(priest, 7);
            war.FavoredWeapons.Add("CFLongsword");
            var item = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(1, 0));
            Assert.That(Weapons.TryStats(item, out var sword));
            Features.ApplyClassChoice(caster, Server.ProtoMan.Index(DoctrineCloisteredId), 7);
            var doctrine = Server.ProtoMan.Index(DoctrineWarpriestId);
            Features.ApplyClassChoice(priest, doctrine, 6);
            Assert.That(Weapons.Rank(war, sword), Is.EqualTo(CFProficiencyRank.Trained));
            Features.ApplyClassChoice(priest, doctrine, 7);
            Assert.That(Weapons.Rank(war, sword), Is.EqualTo(CFProficiencyRank.Expert));
            Assert.That(CFDefense.SpellRank(war), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFDefense.SpellRank(Progress(caster, 7)), Is.EqualTo(CFProficiencyRank.Expert));
            Assert.That(SEntMan.System<CFCriticalSpecializationSystem>().Applies(priest, caster, sword, true),
                Is.EqualTo(CFWeaponGroup.Sword));
        });
    }
}
