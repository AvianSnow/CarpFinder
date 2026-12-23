using System;
using System.Linq;
using Content.Client.CF.Character;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.GOAP.Encounters;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFExperienceSystem))]
public sealed class CFFighterJourneyTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: CFMobSprite
  id: CFFighterJourneyHero
  components:
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private static CFCharacterBuildData NewFighter() => new()
    {
        Class = "Fighter",
        ClassChoices = new() { "FighterStrength", "FighterAthletics" },
        ClassTrainedSkills = new() { "Medicine", "Intimidation", "Stealth", "Survival" },
        ClassFeat = "CFViciousSwing",
        Background = "cf-background-acrobat",
        BackgroundBoost = CFAbility.Strength,
        BackgroundFreeBoost = CFAbility.Constitution,
        Heritage = "LuminousSprite",
        AncestryFeat = "CFSpritesSpark",
        AncestryFreeBoosts = new() { CFAbility.Strength },
        FreeBoosts = new() { CFAbility.Strength, CFAbility.Dexterity, CFAbility.Constitution, CFAbility.Wisdom },
    };

    private CFCombatantComponent Stats(EntityUid hero) => SEntMan.GetComponent<CFCombatantComponent>(hero);

    private int CountAction(EntityUid hero, string id) => SEntMan.System<SharedActionsSystem>().GetActions(hero)
        .Count(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == id);

    [Test]
    public async Task SpriteAcrobatTakesEveryFighterLevelAndSlamsDownAGoblin()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-2, -1, 6, 2), avoidStructures: true);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFFighterJourneyHero", map.Local(3, 0));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("CF-Sprite").WithCFBuild(NewFighter());
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            spawn.ApplyBuild(hero, profile);
            spawn.ApplyBuild(hero, profile);
            var combat = Stats(hero);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(combat.Level, Is.EqualTo(1));
            Assert.That(combat.Size, Is.EqualTo(CFSize.Tiny));
            Assert.That(combat.KeyAbility, Is.EqualTo(CFAbility.Strength));
            Assert.That(combat.LoreNames, Does.Contain("Circus"));
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Athletics"), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, combat, "Acrobatics"), Is.EqualTo(CFProficiencyRank.Trained));
            Assert.That(SEntMan.GetComponent<CFTerrainWalkerComponent>(hero).SteadyBalance);
            Assert.That(options.ReactiveStrike && options.ShieldBlock && options.ViciousSwing);
            Assert.That(CountAction(hero, "CFActSpritesSpark"), Is.EqualTo(1));
        });
        await CheckJournal(hero, 1);

        EntityUid sword = default;
        await Server.WaitAssertion(() =>
        {
            sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(3, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, sword, animate: false));
            LevelToTen(hero, sword);
        });
        await CheckJournal(hero, 10);
        await Server.WaitAssertion(() => SlamDown(hero, map));
        await Server.WaitAssertion(() =>
        {
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(options.QuickShieldBlock && options.CrashingSlam);
            Assert.That(CountAction(hero, "CFActDisarmingStance"), Is.EqualTo(1));
            var fighter = NewFighter();
            fighter.ClassFeat = null;
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var sprite = HumanoidCharacterProfile.DefaultWithSpecies("CF-Sprite");
            spawn.ApplyBuild(hero, sprite.WithCFBuild(fighter));
            CheckProgress(hero, sword, 1);
            Assert.That(options.QuickShieldBlock || options.CrashingSlam || options.ViciousSwing, Is.False);
            Assert.That(CountAction(hero, "CFActDisarmingStance"), Is.Zero);
            Assert.That(CountAction(hero, "CFActSlamDown"), Is.Zero);
            Assert.That(SEntMan.System<CFCharacterFeatureSystem>().HasFeat(hero, "CFCrashingSlam"), Is.False);
            spawn.ApplyBuild(hero, sprite.WithCFBuild(NewFighter()));
            Assert.That(options.ViciousSwing);
            CheckProgress(hero, sword, 1);
            LevelToTen(hero, sword);
            var restored = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(restored.QuickShieldBlock && restored.CrashingSlam && restored.ViciousSwing);
            Assert.That(CountAction(hero, "CFActDisarmingStance"), Is.EqualTo(1));
        });
    }

    private void LevelToTen(EntityUid hero, EntityUid sword)
    {
        // Count only paid Fighter slots. Restore the optional variant even if a replay assertion fails.
        var free = Server.CfgMan.GetCVar(CFCVars.FreeArchetype);
        Server.CfgMan.SetCVar(CFCVars.FreeArchetype, false);
        try
        {
            var xp = SEntMan.System<CFExperienceSystem>();
            xp.AddXp(hero, 9 * CFExperienceComponent.XpPerLevel);
            for (var level = 2; level <= 10; level++)
                TakeLevel(hero, sword, level);
            Assert.That(xp.TryLevelUp(hero), Is.False);
        }
        finally
        {
            Server.CfgMan.SetCVar(CFCVars.FreeArchetype, free);
        }
    }

    private static string Pick(CFLevelSlot slot, int level) => (slot, level) switch
    {
        (CFLevelSlot.ClassFeat, 2) => "CFCombatGrab",
        (CFLevelSlot.ClassFeat, 4) => "CFSlamDown",
        (CFLevelSlot.ClassFeat, 6) => "CFDisarmingStance",
        (CFLevelSlot.ClassFeat, 8) => "CFQuickShieldBlock",
        (CFLevelSlot.ClassFeat, 10) => "CFCrashingSlam",
        (CFLevelSlot.SkillFeat, 2) => "CFTitanWrestler",
        (CFLevelSlot.SkillFeat, 4) => "CFCatFall",
        (CFLevelSlot.SkillFeat, 6) => "CFQuickJump",
        (CFLevelSlot.SkillFeat, 8) => "CFPowerfulLeap",
        (CFLevelSlot.SkillFeat, 10) => "CFQuickSqueeze",
        (CFLevelSlot.GeneralFeat, 3) => "CFDiehard",
        (CFLevelSlot.GeneralFeat, 7) => "CFToughness",
        (CFLevelSlot.SkillIncrease, 3 or 7) => "Athletics",
        (CFLevelSlot.SkillIncrease, 5 or 9) => "Acrobatics",
        (CFLevelSlot.AncestryFeat, 5) => "CFElementalSpark",
        (CFLevelSlot.AncestryFeat, 9) => "CFCharmedSleep",
        _ => throw new InvalidOperationException($"Unexpected level {level} slot {slot}"),
    };

    private void TakeLevel(EntityUid hero, EntityUid sword, int level)
    {
        var prototypes = Server.ProtoMan;
        var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
        var sent = xp.Build!.Clone();
        var slots = CFLevelUp.SlotsAt(prototypes, sent, level);
        Assert.That(slots, Has.Count.EqualTo(level is 5 or 10 ? 3 : 2));
        foreach (var slot in slots)
        {
            if (slot == CFLevelSlot.Boosts)
            {
                sent.BoostsAt(level).AddRange(new[] { CFAbility.Strength, CFAbility.Dexterity, CFAbility.Constitution, CFAbility.Wisdom });
                continue;
            }
            var id = Pick(slot, level);
            if (slot == CFLevelSlot.SkillIncrease)
                Assert.That(CFLevelUp.SkillOptions(prototypes, sent, "Sprite", level).Any(s => s.ID == id), id);
            else
                Assert.That(CFLevelUp.FeatOptions(prototypes, sent, "Sprite", slot, level).Any(f => f.ID == id), id);
            CFLevelUp.SetPick(sent, slot, level, id);
        }

        foreach (var slot in CFLevelUp.NewOptionSlots(prototypes, sent, "Sprite", level))
        {
            var value = slot.Source == "CFElementalSpark" ? "pick:Water" : "Sword";
            Assert.That(CFOptionChoices.Allowed(prototypes, slot.Choice, sent, "Sprite", slot.Source), Does.Contain(value));
            sent.OptionPicks.Add(new CFOptionPick { Source = slot.Source, Slot = slot.Slot, Value = value });
        }

        var scores = SEntMan.GetComponent<CFAbilityScoreComponent>(hero);
        Assert.That(CFLevelUp.UnfilledSlots(prototypes, sent, "Sprite", level, scores.AbilityModifiers), Is.Empty);
        Assert.That(SEntMan.System<CFExperienceSystem>().TryLevelUp(hero, sent));
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        foreach (var slot in slots)
        {
            if (slot == CFLevelSlot.Boosts)
            {
                Assert.That(xp.Build!.BoostsAt(level), Is.EquivalentTo(sent.BoostsAt(level)));
                continue;
            }
            var id = Pick(slot, level);
            Assert.That(CFLevelUp.Pick(xp.Build!, slot, level), Is.EqualTo(id));
            if (slot != CFLevelSlot.SkillIncrease)
                Assert.That(features.HasFeat(hero, id), id);
        }

        CheckProgress(hero, sword, level);
    }

    private void CheckProgress(EntityUid hero, EntityUid sword, int level)
    {
        var prototypes = Server.ProtoMan;
        var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
        var combat = Stats(hero);
        Assert.That(combat.Level, Is.EqualTo(level));
        var increases = new[] { 3, 5, 7, 9 }.Where(l => l <= level).Select(l => Pick(CFLevelSlot.SkillIncrease, l));
        Assert.That(combat.SkillIncreases, Is.EquivalentTo(increases));
        foreach (var skill in new[] { "Athletics", "Acrobatics" })
            Assert.That(CFDefense.SkillRank(prototypes, combat, skill),
                Is.EqualTo(CFSkills.BuildRank(prototypes, xp.Build!, "Sprite", skill, level)), skill);

        var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
        var weapons = SEntMan.System<CFWeaponSystem>();
        Assert.That(weapons.TryStats(sword, out var weapon));
        Assert.That(options.Bravery, Is.EqualTo(level >= 3));
        Assert.That(options.WeaponSpecialization, Is.EqualTo(level >= 7));
        var bonuses = SEntMan.System<CFBonusSystem>();
        Assert.That(bonuses.UpgradeSave(hero, CFDefenseType.Will, CFDegree.Success, new() { "Fear" }),
            Is.EqualTo(level >= 3 ? CFDegree.CriticalSuccess : CFDegree.Success));
        Assert.That(bonuses.UpgradeSave(hero, CFDefenseType.Fortitude, CFDegree.Success, null),
            Is.EqualTo(level >= 9 ? CFDegree.CriticalSuccess : CFDegree.Success));
        var upgrades = SEntMan.TryGetComponent<CFBonusesComponent>(hero, out var saved) ? saved.SaveUpgrades.Count : 0;
        Assert.That(upgrades, Is.EqualTo(level >= 9 ? 2 : level >= 3 ? 1 : 0));

        Assert.That(xp.Build!.OptionPicks.Count(pick => pick.Value == "Sword"), Is.EqualTo(level >= 5 ? 1 : 0));
        Assert.That(combat.ProficiencyRanks.ContainsKey("Sword"), Is.EqualTo(level >= 5));
        var specialization = SEntMan.System<CFCriticalSpecializationSystem>().Applies(hero, hero, weapon, melee: true);
        Assert.That(specialization, Is.EqualTo(level >= 5 ? CFWeaponGroup.Sword : (CFWeaponGroup?) null));
        var rules = SEntMan.TryGetComponent<CFCriticalSpecializationsComponent>(hero, out var critical)
            ? critical.Rules.Count(rule => rule.MinRank == CFProficiencyRank.Master) : 0;
        Assert.That(rules, Is.EqualTo(level >= 5 ? 1 : 0));
        Assert.That(CFDefense.SaveRank(prototypes, combat, "Will"), Is.EqualTo(level >= 3 ? CFProficiencyRank.Expert : CFProficiencyRank.Trained));
        Assert.That(CountAction(hero, "CFActSlamDown"), Is.EqualTo(level >= 4 ? 1 : 0));
        Assert.That(CountAction(hero, "CFActElementalSparkWater"), Is.EqualTo(level >= 5 ? 1 : 0));
        Assert.That(weapons.Rank(combat, weapon), Is.EqualTo(level >= 5 ? CFProficiencyRank.Master : CFProficiencyRank.Expert));
        Assert.That(weapons.SpecializationDamage(combat, options, weapon), Is.EqualTo((level >= 7 ? 3 : 0, 0)));
        Assert.That(CFDefense.PerceptionRank(prototypes, combat), Is.EqualTo(level >= 7 ? CFProficiencyRank.Master : CFProficiencyRank.Expert));
        Assert.That(CFDefense.SaveRank(prototypes, combat, "Fortitude"), Is.EqualTo(level >= 9 ? CFProficiencyRank.Master : CFProficiencyRank.Expert));
    }

    private async Task CheckJournal(EntityUid hero, int level)
    {
        await Pair.RunTicksSync(5);
        var hp = 0;
        var fortitude = 0;
        var will = 0;
        await Server.WaitPost(() =>
        {
            hp = Stats(hero).MaxHp;
            var conditions = SEntMan.System<CFConditionSystem>();
            fortitude = conditions.DefenseModifier(hero, CFDefenseType.Fortitude);
            will = conditions.DefenseModifier(hero, CFDefenseType.Will);
        });
        var local = CEntMan.GetEntity(SEntMan.GetNetEntity(hero));
        await Client.WaitAssertion(() =>
        {
            var sheet = new CFCharacterSheetTab();
            sheet.Update(local);
            string? Text(string name) => sheet.FindControl<Label>(name).Text;
            Assert.That(Text("AncestryLabel"), Does.Contain("Sprite"));
            Assert.That(Text("ClassLabel"), Does.Contain("Fighter").And.Contain(level.ToString()));
            Assert.That(Text("BackgroundLabel"), Does.Contain("Acrobat"));
            Assert.That(Text("BackgroundBenefits"), Does.Contain("Circus Lore").And.Contain("Steady Balance"));
            Assert.That(Text("MaxHpLabel"), Is.EqualTo(hp.ToString()));
            Assert.That(Text("FortModLabel"), Is.EqualTo(CFSkills.FormatSigned(fortitude)));
            Assert.That(Text("WillModLabel"), Is.EqualTo(CFSkills.FormatSigned(will)));
        });
    }

    private void SlamDown(EntityUid hero, CFDevMap map)
    {
        var marker = SEntMan.SpawnAttachedTo("CFEncounterSpawnerGoblinFireteam", map.Local(0, 0));
        var group = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(marker);
        SEntMan.System<CFGOAPEncounterSystem>().Spawn((marker, group));
        Assert.That(group.Members.Select(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID),
            Is.EqualTo(new[] { "CFGoblinCommando", "CFGoblinPyro" }));
        var target = group.Members[0];
        var maneuvers = SEntMan.System<CFManeuverSystem>();
        Assert.That(maneuvers.CanTrip(hero, target), Is.False);
        SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
        Assert.That(maneuvers.CanTrip(hero, target));

        // Isolate the paid action and its follow-up from d20 variance and lethal critical damage.
        var goblin = Stats(target);
        goblin.ArmorClass = 1;
        goblin.PrintedReflex = -50;
        goblin.CurrentHp = goblin.MaxHp = 100;
        var actions = SEntMan.System<SharedActionsSystem>();
        var slam = actions.GetActions(hero).Single(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "CFActSlamDown");
        var attempt = new ActionAttemptEvent(hero, target);
        SEntMan.EventBus.RaiseLocalEvent(slam.Owner, ref attempt);
        Assert.That(attempt.Cancelled, Is.False);
        var pool = SEntMan.GetComponent<CFActionPoolComponent>(hero);
        var before = pool.Stamina;
        actions.PerformAction(hero, slam, new CFActivityTargetEvent { Target = target });
        Assert.That(pool.Stamina, Is.EqualTo(before - 2 * pool.StaminaPerAction));
        Assert.That(goblin.CurrentHp, Is.LessThan(100));
        Assert.That(SEntMan.System<CFConditionSystem>().IsProne(target));
    }
}
