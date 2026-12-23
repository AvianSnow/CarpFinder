using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFSpriteSparkSystem))]
public sealed class CFSpriteSparkTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();
    private CFSpriteSparkSystem Sparks => SEntMan.System<CFSpriteSparkSystem>();

    private EntityUid Sprite(CFDevMap map, string heritage)
    {
        var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(user).Size = CFSize.Tiny;
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(user);
        SEntMan.System<CFActionPoolSystem>().Ensure(user);
        var xp = SEntMan.EnsureComponent<CFExperienceComponent>(user);
        xp.AncestryId = "Sprite";
        xp.Build = new CFCharacterBuildData { Heritage = heritage, AncestryFeat = "CFSpritesSpark" };
        var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFSpritesSpark"));
        Features.ApplyFeat(user, feat);
        Features.ApplyFeat(user, feat);
        return user;
    }

    private Entity<ActionComponent> Action(EntityUid user, string? element)
        => Actions.GetActions(user).Single(a => SEntMan.TryGetComponent<CFSpriteSparkComponent>(a.Owner, out var spark)
            && spark.Element == element);

    private void Upgrade(EntityUid user, string element)
    {
        var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFElementalSpark"));
        Assert.That(feat.Level, Is.EqualTo(5));
        Assert.That(feat.RequiresFeats.Single().Id, Is.EqualTo("CFSpritesSpark"));
        SEntMan.GetComponent<CFCombatantComponent>(user).Level = 5;
        SEntMan.GetComponent<CFExperienceComponent>(user).OptionPicks.Add(new CFOptionPick
        {
            Source = feat.ID,
            Slot = 0,
            Value = CFOptionChoices.NamedPrefix + element,
        });
        Features.ApplyFeat(user, feat);
        Features.ApplyFeat(user, feat);
    }

    [TestCase("Draxie", "Mental")]
    [TestCase("Grig", "Sonic")]
    [TestCase("Melixie", "Poison")]
    [TestCase("Nyktera", "Sonic")]
    [TestCase("Pixie", "Mental")]
    [TestCase("LuminousSprite", "Fire")]
    public async Task HeritageGrantsOneRangedUnarmedSlingStrike(string heritage, string damage)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Sprite(map, heritage);
            var spark = SEntMan.GetComponent<CFSpriteSparkComponent>(Action(user, null).Owner);
            var shot = Sparks.Stats(user, spark)!.Value;
            Assert.That(shot.Ranged && shot.Traits.Unarmed);
            Assert.That(shot.DamageDice, Is.EqualTo(1));
            Assert.That(shot.DamageDie, Is.EqualTo(4));
            Assert.That(shot.DamageType, Is.EqualTo(damage));
            Assert.That(shot.RangeIncrementFeet, Is.EqualTo(20));
            Assert.That(shot.Proficiency, Is.EqualTo(CFMelee.UnarmedProficiency));
            var groups = SEntMan.System<CFCriticalSpecializationSystem>();
            Assert.That(groups.GroupOf(shot), Is.EqualTo(CFWeaponGroup.Sling));
            var fist = SEntMan.System<CFStrikeSystem>().UnarmedStats(user);
            Assert.That(fist.Ranged, Is.False);
            Assert.That(groups.GroupOf(fist), Is.EqualTo(CFWeaponGroup.Brawling));
        });
    }

    [TestCase("Water", "Bludgeoning")]
    [TestCase("Wood", "Vitality")]
    [TestCase("Fire", "Fire")]
    [TestCase("Earth", "Piercing")]
    [TestCase("Metal", "Slashing")]
    public async Task UpgradeRetainsHeritageAndGrantsOnlyChosenElement(string element, string damage)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Sprite(map, "Grig");
            Upgrade(user, element);
            Assert.That(Actions.GetActions(user).Count(a => SEntMan.HasComponent<CFSpriteSparkComponent>(a.Owner)), Is.EqualTo(2));
            var alternate = Action(user, element);
            Assert.That(SEntMan.GetComponent<CFTraitComponent>(alternate.Owner).HasTrait(element));
            var shot = Sparks.Stats(user, SEntMan.GetComponent<CFSpriteSparkComponent>(alternate.Owner))!.Value;
            var original = Sparks.Stats(user, SEntMan.GetComponent<CFSpriteSparkComponent>(Action(user, null).Owner))!.Value;
            Assert.That(shot.DamageType, Is.EqualTo(damage));
            Assert.That(original.DamageType, Is.EqualTo("Sonic"));
            Assert.That(shot.RangeIncrementFeet, Is.EqualTo(30));
            Assert.That(original.RangeIncrementFeet, Is.EqualTo(30));
        });
    }

    [Test]
    public async Task HardRangeLimitSpendsNothingAndValidShotsShareMap()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Sprite(map, "LuminousSprite");
            var foe = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(6, 0));
            var hp = SEntMan.GetComponent<CFCombatantComponent>(foe);
            hp.ArmorClass = -100;
            hp.MaxHp = hp.CurrentHp = 500;
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(user);
            var normal = Action(user, null);
            Actions.PerformAction(user, normal, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(3f));
            Assert.That(pool.MapAttacks, Is.Zero);
            Assert.That(hp.CurrentHp, Is.EqualTo(500));

            SEntMan.System<SharedTransformSystem>().SetCoordinates(foe, map.Local(4, 0));
            Actions.PerformAction(user, normal, new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(2f));
            Assert.That(pool.MapAttacks, Is.EqualTo(1));
            Assert.That(500 - hp.CurrentHp, Is.InRange(1, 8));

            Upgrade(user, "Metal");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(foe, map.Local(6, 0));
            var before = hp.CurrentHp;
            Actions.PerformAction(user, Action(user, "Metal"), new CFActivityTargetEvent { Target = foe });
            Assert.That(pool.Stamina, Is.EqualTo(1f));
            Assert.That(pool.MapAttacks, Is.EqualTo(2));
            Assert.That(before - hp.CurrentHp, Is.InRange(1, 8));
        });
    }
}
