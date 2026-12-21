using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Inventory;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Scent;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Character;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A companion is always the same level as the one it follows.</summary>
[TestFixture]
[TestOf(typeof(CFCompanionSystem))]
public sealed class CFCompanionLevelTest : GameTest
{
    private static readonly ProtoId<CFPetPrototype> PetHorseId = "CFPetHorse";
    private static readonly ProtoId<CFPetPrototype> PetWolfId = "CFPetWolf";

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFCompanionLevelHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFExperience

- type: entity
  parent: CFCompanionLevelHero
  id: CFCompanionLevelArmoredFoe
  components:
  - type: CFCombatant
    armorClass: -100
    maxHp: 500
    currentHp: 500
  - type: CFResistances
    entries:
    - damageType: Piercing
      amount: 999
      exceptMagical: true
";

    private CFDevMap _map = default!;

    private EntityUid SpawnHere(string id) => SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));

    private EntityUid Construct(EntityUid hero)
    {
        var construct = SpawnHere("CFCompanionConstruct");
        SEntMan.System<CFCompanionSystem>().Bind(hero, construct);
        SEntMan.GetComponent<CFCompanionComponent>(construct).PetId = "CFPetConstruct";
        return construct;
    }

    private void GainLevels(EntityUid hero, int levels)
    {
        SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, levels * CFExperienceComponent.XpPerLevel);
    }

    [TestCase("Druid", 4, 8, "CFAnimalCompanion", "CFMatureAnimalCompanionDruid", "CFIncredibleCompanionDruid")]
    [TestCase("Ranger", 6, 10, "CFAnimalCompanionRanger", "CFMatureAnimalCompanionRanger", "CFIncredibleCompanionRanger")]
    [TestCase("Champion", 6, 10, "CFFaithfulSteed", "CFLoyalWarhorse", "CFImposingDestrier")]
    [TestCase("Commander", 6, 10, "CFCommandersCompanion", "CFBattleTestedCompanion", "CFBattleHardenedCompanion")]
    public async Task AdvancedCompanionsRequireTheMatureFeatAndAChoice(string cls, int mature, int at, string young, string upgrade, string id)
    {
        await Server.WaitAssertion(() =>
        {
            var pet = Server.ProtoMan.Index(PetHorseId);
            var feat = Server.ProtoMan.Index<CFFeatPrototype>(id);
            var build = new CFCharacterBuildData { Class = cls, ClassFeat = young, PetId = pet.ID, Level = at };
            if (cls == "Druid")
                build.ClassChoices.Add("OrderAnimal");
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, "Human", feat, at), Is.False);
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, mature, upgrade);
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, "Human", feat, at));
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, at, id);
            Assert.That(CFCompanionGrowth.For(pet, build).Advanced, Is.False);
            var choice = CFOptionChoices.Slots(Server.ProtoMan, build, "Human", at).Single(slot => slot.Source == id);
            var allowed = CFOptionChoices.Allowed(Server.ProtoMan, choice.Choice, build, "Human", id);
            Assert.That(allowed, Is.EquivalentTo(new[] { "pick:CompanionNimble", "pick:CompanionSavage" }));
            build.OptionPicks.Add(new CFOptionPick { Source = id, Value = "pick:CompanionSavage" });
            Assert.That(CFCompanionGrowth.For(pet, build).Savage);
            build.Level = at - 1;
            Assert.That(CFCompanionGrowth.For(pet, build).Advanced, Is.False);
        });
    }

    [TestCase("Nimble", CFSize.Medium, 4, 6, 6)]
    [TestCase("Savage", CFSize.Large, 5, 5, 8)]
    public async Task AdvancedWolfGainsMagicalAttacksAndItsChosenStats(string path, CFSize size, int str, int dex, int damage)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SpawnHere("CFCompanionLevelHero");
            var wolf = SpawnHere("CFCompanionWolf");
            var foe = SEntMan.SpawnAttachedTo("CFCompanionLevelArmoredFoe", _map.Local(1, 0));
            var animal = Server.ProtoMan.Index(PetWolfId);
            var build = new CFCharacterBuildData { Class = "Ranger", ClassFeat = "CFAnimalCompanionRanger", Level = 10, PetId = animal.ID };
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 6, "CFMatureAnimalCompanionRanger");
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 10, "CFIncredibleCompanionRanger");
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.Bind(master, wolf);
            SEntMan.GetComponent<CFCompanionComponent>(wolf).PetId = animal.ID;
            var combat = SEntMan.GetComponent<CFCombatantComponent>(wolf);
            var target = SEntMan.GetComponent<CFCombatantComponent>(foe);
            var strikes = SEntMan.System<CFStrikeSystem>();
            companions.ApplyAnimalStats(wolf, combat, CFPetMath.Present(animal, build, null), build);
            strikes.PerformStrike(wolf, foe, strikes.UnarmedStats(wolf), wolf, melee: true);
            Assert.That(target.CurrentHp, Is.EqualTo(500));

            build.OptionPicks.Add(new CFOptionPick { Source = "CFIncredibleCompanionRanger", Value = "pick:Companion" + path });
            var block = CFPetMath.Present(animal, build, null);
            companions.ApplyAnimalStats(wolf, combat, block, build);
            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(wolf);
            Assert.That(abilities.GetModifier(CFAbility.Strength), Is.EqualTo(str));
            Assert.That(abilities.GetModifier(CFAbility.Dexterity), Is.EqualTo(dex));
            Assert.That(combat.Size, Is.EqualTo(size));
            Assert.That(combat.PrintedDamage, Is.EqualTo(damage));
            Assert.That(combat.PrintedSkills["Athletics"], Is.EqualTo(10 + str + (path == "Savage" ? 4 : 2)));
            Assert.That(combat.PrintedSkills["Acrobatics"], Is.EqualTo(10 + dex + (path == "Nimble" ? 4 : 2)));
            Assert.That(block.Strikes.Single().Damage, Does.StartWith($"2d8+{damage}"));
            strikes.PerformStrike(wolf, foe, strikes.UnarmedStats(wolf), wolf, melee: true);
            Assert.That(target.CurrentHp, Is.LessThan(500));
        });
    }

    [TestCase("CFPetWolf", true, false, 30, 0)]
    [TestCase("CFPetDraftLizard", false, true, 30, 0)]
    [TestCase("CFPetBat", true, false, 0, 20)]
    [TestCase("CFPetTikarUrchinpad", false, false, 0, 0)]
    public async Task TheAnimalHasItsOwnSenses(string petId, bool lowLight, bool dark, int imprecise, int echo)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owner = SpawnHere("CFCompanionLevelHero");
            var build = new CFCharacterBuildData
            {
                Class = "Ranger", PetId = petId, ClassFeat = "CFAnimalCompanionRanger", Level = 1,
            };
            SEntMan.System<CFCharacterSpawnSystem>().EnsureCompanion(owner, build, 1);
            var pair = SEntMan.EntityQueryEnumerator<CFCompanionComponent>();
            var pet = EntityUid.Invalid;
            while (pair.MoveNext(out var candidate, out var companion))
            {
                if (companion.Summoner == owner && companion.PetId == petId)
                    pet = candidate;
            }
            Assert.That(pet.Valid);
            var senses = SEntMan.GetComponent<CFSensesComponent>(pet);
            Assert.That(senses.LowLightVision, Is.EqualTo(lowLight));
            Assert.That(senses.Darkvision, Is.EqualTo(dark));
            Assert.That(senses.ImpreciseFeet, Is.EqualTo(imprecise));
            Assert.That(senses.EcholocationFeet, Is.EqualTo(echo));
            Assert.That(SEntMan.HasComponent<CFSmellerComponent>(pet), Is.EqualTo(echo == 0));
            Assert.That(SEntMan.HasComponent<CFSensesComponent>(owner), Is.False);
            var light = SEntMan.System<CFLightSystem>();
            Assert.That(light.PreciseSense(pet, owner), Is.EqualTo(echo > 0 || petId == "CFPetTikarUrchinpad"));
            if (echo == 0)
                return;

            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(pet, CFConditionKind.Deafened, 1, 60f, owner, 15);
            Assert.That(light.PreciseSense(pet, owner), Is.False);
        });
    }

    [Test]
    public async Task LoyalWarhorseCannotBeTurnedAgainstItsChampion()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owner = SpawnHere("CFCompanionLevelHero");
            var steed = SpawnHere("CFCompanionHorse");
            var build = new CFCharacterBuildData { Class = "Champion", ClassFeat = "CFFaithfulSteed", PetId = "CFPetHorse" };
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, 6, "CFLoyalWarhorse");
            SEntMan.GetComponent<CFExperienceComponent>(owner).Build = build;
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.Bind(owner, steed);
            SEntMan.GetComponent<CFCompanionComponent>(steed).PetId = build.PetId;
            var factions = SEntMan.System<CFFactionSystem>();
            SEntMan.EnsureComponent<CFConditionComponent>(steed).Values[CFConditionKind.Confused] = 1;
            Assert.That(factions.CanHarm(steed, owner));
            var stats = SEntMan.GetComponent<CFCombatantComponent>(owner);
            stats.Level = 6;
            companions.MatchOwnerLevel(owner, stats);
            Assert.That(factions.CanHarm(steed, owner), Is.False);
            Assert.That(factions.CanHarm(steed, SpawnHere("CFCompanionLevelHero")));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(steed).Size, Is.EqualTo(CFSize.Large));
        });
    }

    [TestCase("Ranger", 6, "CFMatureAnimalCompanionRanger")]
    [TestCase("Druid", 4, "CFMatureAnimalCompanionDruid")]
    public async Task MaturingAWolfAppliesThePetSheetOnce(string cls, int level, string feat)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFCompanionLevelHero");
            var build = new CFCharacterBuildData
            {
                Class = cls, PetId = "CFPetWolf", PetBarding = "heavy", Level = 1,
                ClassFeat = cls == "Druid" ? "CFAnimalCompanion" : "CFAnimalCompanionRanger",
            };
            if (cls == "Druid")
                build.ClassChoices.Add("OrderAnimal");
            CFLevelUp.SetPick(build, CFLevelSlot.ClassFeat, level, feat);
            SEntMan.GetComponent<CFExperienceComponent>(hero).Build = build;
            var pet = Server.ProtoMan.Index<CFPetPrototype>(build.PetId);
            Assert.That(CFPetMath.IsMature(pet, build), Is.False);
            SEntMan.System<CFCharacterSpawnSystem>().EnsureCompanion(hero, build, 1);
            var pair = SEntMan.EntityQueryEnumerator<CFCompanionComponent>();
            var wolf = EntityUid.Invalid;
            while (pair.MoveNext(out var candidate, out var companion))
            {
                if (companion.Summoner == hero)
                    wolf = candidate;
            }

            Assert.That(wolf.Valid);
            var body = SEntMan.GetComponent<CFCombatantComponent>(wolf);
            Assert.That(body.Size, Is.EqualTo(CFSize.Small));
            body.CurrentHp -= 3;
            var owner = SEntMan.GetComponent<CFCombatantComponent>(hero);
            owner.Level = build.Level = level;
            var sheet = CFPetMath.Present(pet, build, null);
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, "Human", Server.ProtoMan.Index<CFFeatPrototype>(feat), level));
            Assert.That(sheet.Size, Is.EqualTo("Medium"));
            Assert.That(sheet.Strikes.Single().Damage, Does.StartWith("2d8+3"));
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.MatchOwnerLevel(hero, owner);
            companions.MatchOwnerLevel(hero, owner);
            Assert.That(body.Size, Is.EqualTo(CFSize.Medium));
            Assert.That(body.ArmorClass, Is.EqualTo(sheet.ArmorClass));
            Assert.That(body.MaxHp, Is.EqualTo(6 + 9 * level));
            Assert.That(body.CurrentHp, Is.EqualTo(body.MaxHp - 3));
            Assert.That(body.PrintedAttack, Is.EqualTo(level + 6));
            Assert.That(body.PrintedSkills["Survival"], Is.EqualTo(level + 6));
            Assert.That(body.PrintedSkills["Intimidation"], Is.EqualTo(level + 2));
            Assert.That(body.PrintedReflex, Is.EqualTo(level + 8));
            Assert.That(body.PrintedPerception, Is.EqualTo(level + 6));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(wolf).NaturalDice, Is.EqualTo(2));
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(wolf, "outerClothing"));
            Assert.That(body.ArmorClass, Is.EqualTo(10 + level + 4 + 2), "The grown wolf regained its full Dexterity.");
        });
    }

    [Test]
    public async Task ACompanionLevelsWithItsOwner()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFCompanionLevelHero");
            var construct = Construct(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(construct);
            combat.MaxHp = 18;
            combat.CurrentHp = 10;

            GainLevels(hero, 2);

            Assert.That(combat.Level, Is.EqualTo(3));
            Assert.That(combat.ArmorClass, Is.EqualTo(18), "10 + level 3 + Dexterity 3 + trained 2.");
            Assert.That(combat.MaxHp, Is.EqualTo(34), "10 + (6 + Constitution 2) for 3 levels.");
            Assert.That(combat.CurrentHp, Is.EqualTo(26), "It keeps its wounds and gains the new Hit Points.");
        });
    }

    [Test]
    public async Task AFallenCompanionGainsNoHitPointsYet()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFCompanionLevelHero");
            var construct = Construct(hero);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(construct);
            combat.CurrentHp = 0;

            GainLevels(hero, 1);

            Assert.That(combat.Level, Is.EqualTo(2));
            Assert.That(combat.CurrentHp, Is.EqualTo(0));
            Assert.That(combat.MaxHp, Is.EqualTo(26));
        });
    }

    [Test]
    public async Task OnlyTheOwnersCompanionLevels()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFCompanionLevelHero");
            var stranger = SpawnHere("CFCompanionLevelHero");
            var theirs = Construct(stranger);

            GainLevels(hero, 1);

            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(theirs).Level, Is.EqualTo(1));
        });
    }

    /// <summary>A summon that did not come from a <c>cfPet</c> has no table to level by.</summary>
    [Test]
    public async Task ASummonWithNoPetIsLeftAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SpawnHere("CFCompanionLevelHero");
            var summon = SpawnHere("CFCompanionConstruct");
            SEntMan.System<CFCompanionSystem>().Bind(hero, summon);

            GainLevels(hero, 1);

            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(summon).Level, Is.EqualTo(1));
        });
    }
}
