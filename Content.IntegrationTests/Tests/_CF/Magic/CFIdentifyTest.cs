using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Effects;
using Robust.Shared.Prototypes;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Traits;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>
/// Identify Magic from the examine button: an unidentified uncommon item hides its description, a success shows it
/// with what the item heals or which runes it carries, and a failure waits for a long rest.
/// </summary>
[TestFixture]
[TestOf(typeof(CFIdentifySystem))]
public sealed class CFIdentifyTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFIdentifyTestHuman
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore

- type: entity
  parent: CFHealingPotionMinor
  id: CFIdentifyTestPotion
  description: A test potion that heals.
  components:
  - type: CFItem
    level: 1
    rarity: Uncommon

- type: entity
  parent: CFElixirOfLifeMinor
  id: CFIdentifyTestElixir
  description: Test elixir that restores Hit Points.
  components:
  - type: CFItem
    level: 1
    rarity: Uncommon
";

    private CFDevMap _map = default!;

    private EntityUid Human(int intelligence, bool arcana)
    {
        var mob = SEntMan.SpawnAttachedTo("CFIdentifyTestHuman", _map.Local(0, 0));
        SEntMan.GetComponent<CFAbilityScoreComponent>(mob).AbilityModifiers[CFAbility.Intelligence] = intelligence;
        if (arcana)
            SEntMan.GetComponent<CFCombatantComponent>(mob).TrainedSkills.Add("Arcana");

        return mob;
    }

    private string Examine(EntityUid item, EntityUid examiner)
    {
        return SEntMan.System<ExamineSystemShared>().GetExamineText(item, examiner).ToMarkup();
    }

    [TestCase(CFProficiencyRank.Trained, 2)]
    [TestCase(CFProficiencyRank.Expert, 2)]
    [TestCase(CFProficiencyRank.Master, 1)]
    public async Task QuickIdentificationUsesTheRankOfTheChosenSkill(CFProficiencyRank rank, int cost)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var user = Human(50, true);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.ProficiencyRanks["Arcana"] = rank;
            combat.ProficiencyRanks["Nature"] = CFProficiencyRank.Master;
            Assert.That(identify.IdentifyCost(user, "Arcana"), Is.EqualTo(3));
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFQuickIdentification"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(identify.IdentifyCost(user, "Arcana"), Is.EqualTo(cost));
            var pool = SEntMan.System<CFActionPoolSystem>();
            pool.Ensure(user);
            var before = pool.ReadyCount(user);
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            Assert.That(identify.TryIdentify(user, potion)!.Value.IsSuccess());
            Assert.That(pool.ReadyCount(user), Is.EqualTo(before - cost));
        });
    }

    [Test]
    public async Task AssuredIdentificationPreventsFalseKnowledge()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var user = Human(-60, true);
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFAssuredIdentification"));
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
            Assert.That(identify.TryIdentify(user, potion), Is.EqualTo(CFDegree.Failure));
            Assert.That(identify.Believed(user, potion), Is.Null);
            Assert.That(identify.TryIdentify(user, potion), Is.Null);
        });
    }

    [Test]
    public async Task SeerElfBenefitsOnlyWhereACircumstanceBonusWouldHelp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var user = Human(0, true);
            Assert.That(identify.SeerBonus(user, "Arcana"), Is.Zero);
            SEntMan.EnsureComponent<CFExperienceComponent>(user).Build = new CFCharacterBuildData { Heritage = "SeerElf" };
            Assert.That(identify.SeerBonus(user, "Arcana"), Is.EqualTo(1));
            SEntMan.System<CFBonusSystem>().AddBonus(user, CFBonusStat.SkillChecks,
                CFBonusType.Circumstance, 2, 60f, skill: "Arcana");
            Assert.That(identify.SeerBonus(user, "Arcana"), Is.Zero);
            Assert.That(identify.SeerBonus(user, "Religion"), Is.EqualTo(1));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task AlchemyUsesCraftingAToolkitAndAFreeHand(bool worn)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid user = default, elixir = default;
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            user = Human(50, true);
            elixir = SEntMan.SpawnAttachedTo("CFIdentifyTestElixir", _map.Local(0, 0));
            Assert.That(identify.TryIdentify(user, elixir), Is.Null);
            Assert.That(Identity.Name(elixir, SEntMan, user), Is.EqualTo("unidentified alchemical item"));
            Assert.That(Examine(elixir, user), Does.Not.Contain("Test elixir that restores Hit Points."));
            Assert.That(identify.StartAlchemy(user, elixir), Is.False);
            var hands = SEntMan.System<SharedHandsSystem>();
            var kit = SEntMan.SpawnAttachedTo("CFAlchemistsToolkit", _map.Local(0, 0));
            if (worn)
            {
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(user, kit, "belt", silent: true));
                Assert.That(hands.TryPickupAnyHand(user, elixir));
            }
            else
                Assert.That(hands.TryPickupAnyHand(user, kit));
            Assert.That(identify.StartAlchemy(user, elixir), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Crafting");
            var magic = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            Assert.That(identify.StartAlchemy(user, magic), Is.False);
            Assert.That(identify.StartAlchemy(user, elixir));
            Assert.That(identify.Knows(user, elixir), Is.False);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            Assert.That(identify.Knows(user, elixir));
            Assert.That(Examine(elixir, user), Does.Contain("Test elixir that restores Hit Points."));
            Assert.That(identify.StartAlchemy(user, elixir), Is.False);
            Assert.That(identify.Knows(Human(0, true), elixir), Is.False);
        });
    }

    [Test]
    public async Task BothHandsFullOrLosingTheToolkitStopsIdentification()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid user = default, elixir = default, kit = default;
        await Server.WaitAssertion(() =>
        {
            user = Human(50, false);
            var hands = SEntMan.System<SharedHandsSystem>();
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Crafting");
            kit = SEntMan.SpawnAttachedTo("CFAlchemistsToolkit", _map.Local(0, 0));
            elixir = SEntMan.SpawnAttachedTo("CFIdentifyTestElixir", _map.Local(0, 0));
            Assert.That(hands.TryPickupAnyHand(user, kit));
            Assert.That(hands.TryPickupAnyHand(user, elixir));
            var system = SEntMan.System<CFIdentifySystem>();
            Assert.That(system.StartAlchemy(user, elixir), Is.False);
            Assert.That(hands.TryDrop(user, elixir));
            Assert.That(system.StartAlchemy(user, elixir));
        });
        await RunSeconds(2);
        await Server.WaitPost(() => SEntMan.DeleteEntity(kit));
        await RunSeconds(14);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFIdentifySystem>().Knows(user, elixir), Is.False));
    }

    [Test]
    public async Task IdentityDependsOnTheViewerAndDoesNotRenameTheItem()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var expert = Human(50, true);
            var other = Human(0, false);
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            var original = Identity.Name(potion, SEntMan);
            Assert.That(Identity.Name(potion, SEntMan, expert), Is.EqualTo("unidentified potion"));
            Assert.That(identify.TryIdentify(expert, potion)!.Value.IsSuccess());
            Assert.That(Identity.Name(potion, SEntMan, expert), Is.EqualTo(original));
            Assert.That(Identity.Name(potion, SEntMan, other), Is.EqualTo("unidentified potion"));
            var knowledge = SEntMan.EnsureComponent<CFMagicKnowledgeComponent>(other);
            knowledge.Known[identify.KindOf(potion)] = "CFDagger";
            var dagger = SEntMan.SpawnAttachedTo("CFDagger", _map.Local(0, 0));
            Assert.That(Identity.Name(potion, SEntMan, other), Is.EqualTo(Identity.Name(dagger, SEntMan)));
            Assert.That(Identity.Name(potion, SEntMan), Is.EqualTo(original));
            var common = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(0, 0));
            Assert.That(Identity.Name(common, SEntMan, other), Is.EqualTo(Identity.Name(common, SEntMan)));
        });
    }

    [Test]
    public async Task OnlyACriticalIdentificationRevealsACurseAndOrdinaryCopiesStaySeparate()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            var plain = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            SEntMan.EnsureComponent<CFTraitComponent>(potion).Traits.Add("Cursed");
            Assert.That(identify.KindOf(potion), Is.Not.EqualTo(identify.KindOf(plain)));

            var reader = Human(50, true);
            var knowledge = SEntMan.EnsureComponent<CFMagicKnowledgeComponent>(reader);
            var kind = identify.KindOf(potion);
            knowledge.Known[kind] = kind;
            Assert.That(Examine(potion, reader), Does.Not.Contain("carries a curse"));
            Assert.That(identify.TryIdentify(reader, potion), Is.Null);
            Assert.That(identify.Knows(reader, plain), Is.False);

            foreach (var item in new[] { potion, plain })
            {
                var identified = false;
                for (var i = 0; i < 20; i++)
                {
                    var expert = Human(50, true);
                    if (identify.TryIdentify(expert, item) != CFDegree.CriticalSuccess)
                        continue;
                    var text = Examine(item, expert);
                    Assert.That(text, Does.Contain(item == potion ? "carries a curse" : "no curse"));
                    Assert.That(Examine(item, reader), Does.Not.Contain("carries a curse"));
                    identified = true;
                    break;
                }
                Assert.That(identified);
            }
        });
    }

    [Test]
    public async Task AnUncommonPotionIsHiddenUntilIdentified()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var mob = Human(30, arcana: true);
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));

            var text = Examine(potion, mob);
            Assert.That(text, Does.Contain("some sort of potion"));
            Assert.That(text, Does.Not.Contain("A test potion that heals."));
            Assert.That(text, Does.Contain("not identified"));
            Assert.That(text, Does.Not.Contain("Heals"));

            var degree = identify.TryIdentify(mob, potion);
            Assert.That(degree, Is.Not.Null);
            Assert.That(degree!.Value.IsSuccess(), "+30 Intelligence beats a level 1 DC even on a 1.");

            text = Examine(potion, mob);
            Assert.That(text, Does.Contain("A test potion that heals."));
            Assert.That(text, Does.Contain("identified as"));
            Assert.That(text, Does.Contain("Heals [color=white]1d8"));
            Assert.That(identify.TryIdentify(mob, potion), Is.Null, "Nothing more to learn.");

            // Another of the same kind is known too, and the minor healing potion, being common, was never hidden.
            var second = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));
            Assert.That(identify.Knows(mob, second));
            var common = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(0, 0));
            Assert.That(Examine(common, Human(0, arcana: false)), Does.Not.Contain("some sort of potion"));
        });
    }

    [Test]
    public async Task UntrainedCannotTryAndAFailureWaitsForALongRest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", _map.Local(0, 0));

            var untrained = Human(30, arcana: false);
            Assert.That(identify.TryIdentify(untrained, potion), Is.Null);
            Assert.That(identify.Knows(untrained, potion), Is.False);

            // -30 cannot succeed: a 20 only lifts a critical failure to a failure.
            var dunce = Human(-30, arcana: true);
            var degree = identify.TryIdentify(dunce, potion);
            Assert.That(degree, Is.EqualTo(CFDegree.Failure).Or.EqualTo(CFDegree.CriticalFailure));

            var knowledge = SEntMan.GetComponent<CFMagicKnowledgeComponent>(dunce);
            var kind = identify.KindOf(potion);
            if (degree == CFDegree.Failure)
            {
                Assert.That(knowledge.Failed, Does.Contain(kind));
                Assert.That(identify.TryIdentify(dunce, potion), Is.Null, "No second try before a long rest.");
                identify.ForgetFailures(dunce);
                Assert.That(knowledge.Failed, Is.Empty);
            }
            else
            {
                // A critical failure believes it is some other potion, and reads as that one.
                Assert.That(knowledge.Known[kind], Is.Not.EqualTo(kind));
                Assert.That(Examine(potion, dunce), Does.Not.Contain("A test potion that heals."));
                Assert.That(Examine(potion, dunce), Does.Contain("identified as"));
            }
        });
    }

    [Test]
    public async Task StrikingDiceAndRunesShowOnceIdentified()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var mob = Human(30, arcana: true);
            var sword = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0));
            var runes = SEntMan.EnsureComponent<CFWeaponRunesComponent>(sword);
            runes.Potency = 1;
            runes.Striking = 1;

            Assert.That(SEntMan.System<CFWeaponSystem>().TryStats(sword, out var stats));
            var text = Examine(sword, mob);
            Assert.That(text, Does.Contain($"Damage: [color=white]{stats.DamageDice - 1}d"), "The striking die is hidden.");
            Assert.That(text, Does.Contain("not identified"));
            Assert.That(text, Does.Not.Contain("Runes"));

            Assert.That(identify.TryIdentify(mob, sword)!.Value.IsSuccess());
            text = Examine(sword, mob);
            Assert.That(text, Does.Contain($"Damage: [color=white]{stats.DamageDice}d"));
            Assert.That(text, Does.Contain("Runes: [color=violet]+1 striking"));

            // A plain longsword is not magic: nothing to identify.
            var plain = SEntMan.SpawnAttachedTo("CFLongsword", _map.Local(0, 0));
            Assert.That(identify.Knows(mob, plain));
            Assert.That(Examine(plain, mob), Does.Not.Contain("Magic:"));
        });
    }
}

[TestFixture]
public sealed class CFIdentifyTestClient : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task LearningTheNameUpdatesOnlyThatViewersLabel()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid expert = default, other = default, potion = default;
        await Server.WaitPost(() =>
        {
            expert = SEntMan.SpawnAttachedTo("CFIdentifyTestHuman", map.Local(0, 0));
            other = SEntMan.SpawnAttachedTo("CFIdentifyTestHuman", map.Local(1, 0));
            potion = SEntMan.SpawnAttachedTo("CFIdentifyTestPotion", map.Local(0, 0));
            SEntMan.GetComponent<CFAbilityScoreComponent>(expert).AbilityModifiers[CFAbility.Intelligence] = 100;
            SEntMan.GetComponent<CFCombatantComponent>(expert).TrainedSkills.Add("Arcana");
        });
        await Pair.RunTicksSync(10);

        var bottle = CEntMan.GetEntity(SEntMan.GetNetEntity(potion));
        var viewer = CEntMan.GetEntity(SEntMan.GetNetEntity(expert));
        var bystander = CEntMan.GetEntity(SEntMan.GetNetEntity(other));
        await Client.WaitAssertion(() =>
            Assert.That(Identity.Name(bottle, CEntMan, viewer), Is.EqualTo("unidentified potion")));

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFIdentifySystem>().TryIdentify(expert, potion)!.Value.IsSuccess()));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Identity.Name(bottle, CEntMan, viewer), Is.EqualTo(Identity.Name(bottle, CEntMan)));
            Assert.That(Identity.Name(bottle, CEntMan, bystander), Is.EqualTo("unidentified potion"));
        });
    }
}
