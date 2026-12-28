using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>Recognize Spell, Oddity Identification, Train Animal, Courtly Graces, Experienced Smuggler and Terrain Expertise.</summary>
[TestFixture]
public sealed class CFBackgroundSkillFeatActionsTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSkillFeatActionTestHero
  components:
  - type: CFCombatant
    level: 3
    maxHp: 60
    currentHp: 60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFExperience
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFSkillFeatActionTestHero
  id: CFSkillFeatActionTestFoe
  components:
  - type: CFFaction
    faction: Monster

- type: cfBackground
  id: CFSkillFeatActionTestReader
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFRecognizeSpell ]

- type: cfBackground
  id: CFSkillFeatActionTestRoamer
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFTerrainExpertise ]
";

    private CFDevMap _map = default!;
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();
    private CFReactionSystem Reactions => SEntMan.System<CFReactionSystem>();

    private EntityUid Hero(params string[] trained)
    {
        var hero = SEntMan.SpawnAttachedTo("CFSkillFeatActionTestHero", _map.Local(0, 0));
        Combat(hero).TrainedSkills.AddRange(trained);
        return hero;
    }

    private EntityUid Foe() => SEntMan.SpawnAttachedTo("CFSkillFeatActionTestFoe", _map.Local(1, 0));

    private CFCombatantComponent Combat(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid);

    private CFCombatOptionsComponent Options(EntityUid uid) => SEntMan.GetComponent<CFCombatOptionsComponent>(uid);

    private void Ability(EntityUid uid, CFAbility ability, int modifier)
        => SEntMan.GetComponent<CFAbilityScoreComponent>(uid).AbilityModifiers[ability] = modifier;

    private void Take(EntityUid hero, string feat, string pick = null)
    {
        if (pick != null)
            SEntMan.GetComponent<CFExperienceComponent>(hero).OptionPicks.Add(new CFOptionPick { Source = feat, Slot = 0, Value = pick });

        SEntMan.System<CFCharacterSpawnSystem>().ApplyFeat(hero, Server.ProtoMan.Index<CFFeatPrototype>(feat));
    }

    private CFSpellComponent Spell(string id) => SEntMan.GetComponent<CFSpellComponent>(SEntMan.Spawn(id, MapCoordinates.Nullspace));

    [Test]
    public async Task RecognizeSpellSpendsTheReactionOnAnEnemysSpell()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Occultism");
            var foe = Foe();
            var fear = Spell("CFFear");
            Reactions.RecognizeSpell(foe, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Zero, "Not without the feat.");

            Take(hero, "CFRecognizeSpell");
            Reactions.RecognizeSpell(hero, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Zero, "Not its own spell.");
            Reactions.RecognizeSpell(foe, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Not.Zero);

            // Its own Fear is ready, so it knows the spell and keeps the reaction.
            Options(hero).ReactionSpent = 0;
            CFCastingEntries.EnsureMain(SEntMan.EnsureComponent<CFSpellbookComponent>(hero)).Repertoire.Add("Fear");
            Reactions.RecognizeSpell(foe, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Zero);
        });
    }

    [Test]
    public async Task ReactiveStrikeAboveItKeepsTheReaction()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Occultism");
            var foe = Foe();
            var fear = Spell("CFFear");
            Take(hero, "CFRecognizeSpell");
            Options(hero).ReactiveStrike = true;
            Reactions.AddEntry(hero, CFReactionSystem.ReactiveStrikeKey, "cf-reaction-name-reactive-strike", 5);
            Reactions.RecognizeSpell(foe, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Zero);

            Assert.That(Reactions.Reorder(hero, new() { CFReactionSystem.RecognizeSpellKey, CFReactionSystem.ReactiveStrikeKey }));
            Reactions.RecognizeSpell(foe, fear);
            Assert.That(Options(hero).ReactionSpent, Is.Not.Zero);
        });
    }

    [Test]
    public async Task RecognizeSpellIsAutomaticUpToARankAndOtherwiseACheck()
    {
        Assert.That(new[] { CFProficiencyRank.Untrained, CFProficiencyRank.Trained, CFProficiencyRank.Expert, CFProficiencyRank.Master, CFProficiencyRank.Legendary }
            .Select(CFReactionSystem.RecognizedRank), Is.EqualTo(new[] { -1, 2, 4, 6, 10 }));

        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Arcana");
            var foe = Foe();
            Take(hero, "CFRecognizeSpell");

            CFDegree? Try(string id, int intelligence)
            {
                Ability(hero, CFAbility.Intelligence, intelligence);
                Options(hero).ReactionSpent = 0;
                var spell = Spell("CF" + id);
                return Reactions.TryRecognize((hero, Options(hero)), foe, spell, Server.ProtoMan.Index(spell.Spell));
            }

            // Force Barrage is rank 1, so a hopeless modifier does not matter. Fireball is rank 3.
            Assert.That(Try("ForceBarrage", -60), Is.EqualTo(CFDegree.Success));
            Assert.That(Try("Fireball", -60)?.IsSuccess(), Is.False);
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.TakeRecognized(hero, foe), Is.Zero);
            // A natural 1 lowers the result by a step, so it can take more than one try.
            var degree = Try("Fireball", 60);
            for (var i = 0; i < 20 && degree != CFDegree.CriticalSuccess; i++)
                degree = Try("Fireball", 60);
            Assert.That(degree, Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(bonuses.TakeRecognized(hero, foe), Is.EqualTo(1));
            Assert.That(bonuses.TakeRecognized(hero, foe), Is.Zero, "Good for one roll.");

            Combat(hero).TrainedSkills.Clear();
            Assert.That(Try("Fireball", 60), Is.Null, "Not trained in the skill.");
        });
    }

    [Test]
    public async Task OddityIdentificationOnlyHelpsWithItsTraits()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = SEntMan.System<CFIdentifySystem>();
            var hero = Hero("Occultism");
            var potion = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(0, 0));
            Take(hero, "CFOddityIdentification");
            Assert.That(identify.IdentifyBonus(hero, "Occultism", potion), Is.Zero);
            SEntMan.EnsureComponent<CFTraitComponent>(potion).Traits.Add("Mental");
            Assert.That(identify.IdentifyBonus(hero, "Occultism", potion), Is.EqualTo(2));
            Assert.That(identify.IdentifyBonus(hero, "Arcana", potion), Is.Zero);
        });
    }

    [Test]
    public async Task ATaughtAnimalObeysWithoutACheck()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mounts = SEntMan.System<CFTrainedMountSystem>();
            var hero = Hero("Nature");
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            var animal = SEntMan.SpawnAttachedTo("CFTrainedHorse", _map.Local(1, 0));
            var mount = SEntMan.GetComponent<CFTrainedMountComponent>(animal);
            Assert.That(mounts.StartTraining(hero, (animal, mount), CFAnimalOrder.Stay), Is.False);
            Take(hero, "CFTrainAnimal");
            Assert.That(mounts.StartTraining(hero, (animal, mount), CFAnimalOrder.Stay));

            Ability(hero, CFAbility.Wisdom, -60);
            Assert.That(mounts.Train(hero, (animal, mount), CFAnimalOrder.Stay).IsSuccess(), Is.False);
            var skills = SEntMan.GetComponent<CFSkillActionsComponent>(hero);
            Assert.That(skills.Worked, "It was the day's job.");
            Assert.That(mounts.StartTraining(hero, (animal, mount), CFAnimalOrder.Stay), Is.False);

            skills.Worked = false;
            Ability(hero, CFAbility.Wisdom, 60);
            Assert.That(mounts.Train(hero, (animal, mount), CFAnimalOrder.Stay).IsSuccess());
            Ability(hero, CFAbility.Wisdom, -60);
            pool.Stamina = 3f;
            Assert.That(mounts.Order(hero, animal, CFAnimalOrder.Stay));
            Assert.That(mounts.Order(hero, animal, CFAnimalOrder.Seek), Is.False, "Only what it was taught.");
            Assert.That(mounts.Knows(mount, Hero("Nature"), CFAnimalOrder.Stay), Is.False, "And only for its trainer.");
        });
    }

    [Test]
    public async Task CourtlyGracesUsesSocietyOnThoseOfStanding()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var attitudes = SEntMan.System<CFNpcAttitudeSystem>();
            var hero = Hero("Society");
            SEntMan.EnsureComponent<CFLanguagesComponent>(hero).Known.Add("Common");
            Ability(hero, CFAbility.Intelligence, 60);
            var keeper = SEntMan.SpawnAttachedTo("CFMobUristShopkeeper", _map.Local(1, 0));
            Assert.That(attitudes.ImpressionSkill(hero, keeper, out _), Is.EqualTo("Diplomacy"));
            SEntMan.EnsureComponent<CFPreparedDisguiseComponent>(hero);
            Assert.That(attitudes.Impersonate(hero, keeper, asNoble: true), Is.False);

            Take(hero, "CFCourtlyGraces");
            Assert.That(attitudes.ImpressionSkill(hero, keeper, out var ability), Is.EqualTo("Society"));
            Assert.That(ability, Is.EqualTo(CFAbility.Intelligence));
            Assert.That(attitudes.ImpressionSkill(hero, Foe(), out _), Is.EqualTo("Diplomacy"));

            Assert.That(attitudes.Impersonate(hero, keeper, asNoble: true));
            Assert.That(SEntMan.GetComponent<CFPreparedDisguiseComponent>(hero).Role, Is.EqualTo(CFPreparedDisguiseComponent.Noble));
            Assert.That(SEntMan.GetComponent<CFConversationComponent>(keeper).Speakers[hero].DisguiseBelieved, "Society at +60 cannot fail.");
        });
    }

    [Test]
    public async Task AConcealedItemIsHardToStealAndASmugglerNeverRollsLow()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var actions = SEntMan.System<CFSkillActionSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero,
                HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(new CFCharacterBuildData { Class = "Fighter" }));
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            // Pockets hang on the outfit.
            Assert.That(inventory.TryEquip(hero, SEntMan.SpawnAttachedTo("CFClothingCommonOutfit", _map.Local(0, 0)), "jumpsuit", force: true));
            var foe = Foe();
            Ability(foe, CFAbility.Wisdom, 0);

            EntityUid Hide(int dexterity, out int seen, out int total)
            {
                pool.Stamina = 3f;
                Ability(hero, CFAbility.Dexterity, dexterity);
                var item = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(0, 0));
                Assert.That(hands.TryPickupAnyHand(hero, item));
                Assert.That(actions.TryConceal(hero, item, out var witnesses));
                Assert.That(pool.Stamina, Is.EqualTo(2f));
                Assert.That(hands.IsHolding(hero, item), Is.False);
                seen = witnesses.Count;
                total = SEntMan.GetComponent<CFConcealedComponent>(item).Stealth;
                return item;
            }

            var seenItem = Hide(-60, out var witnessed, out _);
            Assert.That(witnessed, Is.EqualTo(1));
            Assert.That(inventory.TryGetContainingSlot(seenItem, out _));
            SEntMan.DeleteEntity(seenItem);

            var hidden = Hide(60, out witnessed, out _);
            Assert.That(witnessed, Is.Zero);
            var thief = foe;
            Combat(thief).TrainedSkills.Add("Thievery");
            Ability(thief, CFAbility.Dexterity, 60);
            SEntMan.EnsureComponent<CFActionPoolComponent>(thief).Stamina = 3f;
            Assert.That(actions.TrySteal(thief, hero), Is.False, "The pocket seems empty.");
            Assert.That(inventory.TryGetContainingSlot(hidden, out var slot));
            Assert.That(inventory.TryUnequip(hero, slot!.Name, silent: true, force: true));
            SEntMan.DeleteEntity(hidden);

            Assert.That(actions.SmugglerDie(hero), Is.EqualTo(1));
            Take(hero, "CFExperiencedSmuggler");
            Assert.That(actions.SmugglerDie(hero), Is.EqualTo(10));
            for (var i = 0; i < 15; i++)
            {
                var item = Hide(0, out _, out var total);
                Assert.That(total, Is.GreaterThanOrEqualTo(10));
                SEntMan.DeleteEntity(item);
            }

            Combat(hero).ProficiencyRanks["Stealth"] = CFProficiencyRank.Master;
            Assert.That(actions.SmugglerDie(hero), Is.EqualTo(15));

            Assert.That(actions.PayLevel(hero, CFAbilitySkill.Lore, 3), Is.EqualTo(3));
            Combat(hero).LoreNames.Add("Underworld");
            Assert.That(actions.PayLevel(hero, CFAbilitySkill.Lore, 3), Is.EqualTo(4));
            Assert.That(actions.PayLevel(hero, CFAbilitySkill.Crafting, 3), Is.EqualTo(3));
        });
    }

    [Test]
    public async Task TerrainExpertiseReadsTheGround()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero("Survival");
            Take(hero, "CFTerrainExpertise", nameof(CFFavoredTerrain.Arctic));
            var maps = SEntMan.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
            var around = SEntMan.System<CFSurroundingsSystem>();
            void Floor(string id) => maps.SetTile(_map.Grid, grid, _map.Origin, new Tile(tiles[id].TileId));

            Floor("CFFloorGrass");
            Assert.That(around.IsIn(hero, CFFavoredTerrain.Plains));
            Assert.That(Conditions.SkillBonus(hero, "Survival"), Is.Zero);
            Floor("CFFloorSnow");
            Assert.That(around.IsIn(hero, CFFavoredTerrain.Arctic));
            Assert.That(Conditions.SkillBonus(hero, "Survival"), Is.EqualTo(1));
            Assert.That(Conditions.SkillBonus(hero, "Nature"), Is.Zero);

            Floor("CFFloorGrass");
            for (var i = 0; i < 3; i++)
                SEntMan.SpawnAttachedTo("CFFloraTreeGreen", _map.Local(1, 0));
            Assert.That(around.IsIn(hero, CFFavoredTerrain.Forest));
            Assert.That(around.IsIn(hero, CFFavoredTerrain.Plains), Is.False);
        });
    }

    [Test]
    public async Task ChangingBackgroundTakesTheReactionAndTheTerrain()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            void Build(string background, string terrain = null)
            {
                var build = new CFCharacterBuildData { Class = "Wizard", Background = background };
                if (terrain != null)
                    build.OptionPicks.Add(new CFOptionPick { Source = "CFTerrainExpertise", Slot = 0, Value = terrain });
                SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
            }

            bool Listed() => SEntMan.TryGetComponent(hero, out CFReactionOrderComponent order)
                             && order.Entries.Any(entry => entry.Key == CFReactionSystem.RecognizeSpellKey);
            CFFavoredTerrain? Terrain() => SEntMan.TryGetComponent(hero, out CFSkillFeatsComponent feats) ? feats.Terrain : null;

            Build("CFSkillFeatActionTestReader");
            Assert.That(Options(hero).RecognizeSpell && Listed());
            Build("CFSkillFeatActionTestRoamer", "Desert");
            Assert.That(Options(hero).RecognizeSpell || Listed(), Is.False);
            Assert.That(Terrain(), Is.EqualTo(CFFavoredTerrain.Desert));
            Build("CFSkillFeatActionTestRoamer", "Swamp");
            Assert.That(Terrain(), Is.EqualTo(CFFavoredTerrain.Swamp));
            Build("CFSkillFeatActionTestReader");
            Assert.That(Terrain(), Is.Null);
            Assert.That(Options(hero).RecognizeSpell && Listed(), "It comes back.");
        });
    }
}
