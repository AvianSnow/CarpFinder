using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.Character;
using Content.Server.CF.Rest;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

[TestFixture]
[TestOf(typeof(CFKitsuneSystem))]
public sealed class CFKitsuneTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFKitsuneSystem Kitsune => SEntMan.System<CFKitsuneSystem>();
    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();
    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private void Build(EntityUid user, CFCharacterBuildData build, string ancestry = "Kitsune")
    {
        var species = Server.ProtoMan.Index<CFAncestryPrototype>(ancestry).Species;
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(user,
            HumanoidCharacterProfile.DefaultWithSpecies(species).WithCFBuild(build));
    }

    private EntityUid? Action(EntityUid user, string id)
        => SEntMan.System<SharedActionsSystem>().GetActions(user)
            .Where(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id)
            .Select(a => (EntityUid?) a.Owner).SingleOrDefault();

    private bool Shape(EntityUid user) => Kitsune.ChangeShape(user,
        SEntMan.GetComponent<CFBattleFormSpellComponent>(Action(user, "CFActKitsuneShape")!.Value));

    private static CFOptionPick Pick(string value)
        => new() { Source = "CFKitsuneSpellFamiliarity", Slot = 0, Value = value };

    [Test]
    public async Task ChangingHeritageRestoresBodyAndOnlyCurrentGrants()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var sky = new CFCharacterBuildData { Heritage = "EmptySkyKitsune" };
            sky.OptionPicks.Add(Pick("Daze"));
            var slot = CFOptionChoices.DailySlots(Server.ProtoMan, sky, "Kitsune", 1).Single();
            Assert.That(CFOptionChoices.Allowed(Server.ProtoMan, slot.Choice, sky, "Kitsune"),
                Is.EquivalentTo(new[] { "Daze", "ForbiddingWard", "Figment" }));
            Build(user, sky);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            var originalDie = options.NaturalDie;
            Assert.That(Action(user, "CFDaze"), Is.Not.Null);
            Assert.That(SEntMan.System<CFEffectSystem>().SourceTraits(Action(user, "CFDaze")!.Value).Contains("Divine"), Is.True);
            Assert.That(Shape(user), Is.True);
            Assert.That(SEntMan.GetComponent<CFHumanoidFormComponent>(user).Ancestry.Id, Is.EqualTo("Human"));

            Build(user, new CFCharacterBuildData { Heritage = "EarthlyWildsKitsune" });
            Assert.That(SEntMan.HasComponent<CFHumanoidFormComponent>(user), Is.False);
            Assert.That(Action(user, "CFDaze"), Is.Null);
            Assert.That(options.NaturalDie, Is.EqualTo(6));
            Assert.That(options.NaturalFinesse, Is.True);
            Assert.That(Shape(user), Is.True);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            Assert.That(combat.Size, Is.EqualTo(CFSize.Tiny));
            Assert.That(combat.PrintedSkills["Athletics"], Is.EqualTo(-4));
            Assert.That(SEntMan.GetComponent<CFBattleFormComponent>(user).NoStrikes, Is.True);

            Build(user, sky);
            Assert.That(combat.Size, Is.EqualTo(CFSize.Medium));
            Assert.That(combat.PrintedSkills.ContainsKey("Athletics"), Is.False);
            Assert.That(options.NaturalDie, Is.EqualTo(originalDie));
            Assert.That(Action(user, "CFDaze"), Is.Not.Null);
            var daily = SEntMan.System<CFDailyChoiceSystem>();
            Assert.That(daily.TrySetPlan(user, [Pick("Light")]), Is.False);
            Assert.That(daily.TrySetPlan(user, [Pick("Figment")]), Is.True);
            daily.Apply(user);
            Assert.That(Action(user, "CFDaze"), Is.Null);
            Assert.That(SEntMan.GetComponent<CFSpellComponent>(Action(user, "CFFigment")!.Value).Entry,
                Is.EqualTo("innate:Kitsune"));
        });
    }

    [Test]
    public async Task DarkFieldsOnlyReactsToNewFearOncePerHour()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("MobHuman", map.Local(2, 0));
            Build(user, new CFCharacterBuildData { Heritage = "DarkFieldsKitsune" });
            var target = SEntMan.EnsureComponent<CFCombatantComponent>(foe);
            target.Level = 6;
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            Assert.That(options.IntimidatingGlare, Is.True);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            Conditions.ApplyFrightened(foe, 1);
            Assert.That(combat.TemporaryHp, Is.EqualTo(6));
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
            options.ReactionSpent = 0;
            combat.TemporaryHp = 0;
            Conditions.ReduceFrightened(foe, 1);
            Conditions.ApplyFrightened(foe, 1);
            Assert.That(combat.TemporaryHp, Is.Zero);
            Assert.That(options.ReactionSpent, Is.Zero);
            SEntMan.GetComponent<CFKitsuneComponent>(user).FearReady = default;
            Conditions.ApplyFrightened(foe, 2);
            Assert.That(options.ReactionSpent, Is.Zero);
            Conditions.ReduceFrightened(foe, 2);
            target.Level = 1;
            Conditions.ApplyFrightened(foe, 1);
            Assert.That(combat.TemporaryHp, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task OrbGoesDormantUntilRestAndLeavesWithItsAncestry()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var envoy = new CFCharacterBuildData { Heritage = "CelestialEnvoyKitsune", AncestryFeat = "CFStarOrb" };
            Build(user, envoy);
            var orb = SEntMan.GetComponent<CFStarOrbComponent>(user);
            Assert.That(orb.Orb, Is.Not.Null);
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            Conditions.RollDefense(user, CFDefenseType.Will, 15, out _);
            Assert.That(options.ReactionSpent, Is.Zero);
            Conditions.RollDefense(user, CFDefenseType.Will, 15, out _, ["Divine"]);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));

            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.Level = 5;
            Features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFRekindledLight"));
            Assert.That(Kitsune.TryRekindle(user, combat), Is.False);
            options.ReactionSpent = 0;
            combat.CurrentHp = 0;
            Assert.That(SEntMan.System<CFReactionSystem>().TrySurviveDrop(user, combat), Is.True);
            Assert.That(combat.CurrentHp, Is.EqualTo(6));
            Assert.That(combat.Wounded, Is.EqualTo(1));
            options.ReactionSpent = 0;
            Assert.That(Kitsune.TryRekindle(user, combat), Is.False);
            SEntMan.System<CFLongRestSystem>().LongRest(user);
            Assert.That(orb.Dormant, Is.False);

            Build(user, new CFCharacterBuildData(), "Human");
            Assert.That(SEntMan.HasComponent<CFStarOrbComponent>(user), Is.False);
            Assert.That(SEntMan.HasComponent<CFKitsuneComponent>(user), Is.False);
            Assert.That(Action(user, "CFActKitsuneShape"), Is.Null);
            Build(user, envoy);
            Assert.That(SEntMan.GetComponent<CFStarOrbComponent>(user).Orb, Is.Not.EqualTo(orb.Orb));
            Assert.That(Shape(user), Is.True);
        });
    }

    [Test]
    public async Task FeatsUseBetterImpersonationSkillAndAllowFoxJumps()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Build(user, new CFCharacterBuildData { Heritage = "DarkFieldsKitsune" });
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.PrintedSkills["Performance"] = 14;
            combat.PrintedSkills["Athletics"] = 9;
            var attitude = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(attitude.ImpersonationSkill(user), Is.EqualTo("Deception"));
            Features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFSevenChangesPerformance"));
            Assert.That(attitude.ImpersonationSkill(user), Is.EqualTo("Performance"));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(user).QuickDisguise, Is.True);
            combat.Level = 5;
            Features.ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFVulpineScamper"));
            Assert.That(Shape(user), Is.True);
            var fox = SEntMan.GetComponent<CFKitsuneFoxComponent>(user);
            Assert.That(combat.PrintedSkills["Athletics"] + fox.JumpBonus, Is.EqualTo(9));
            Assert.That(Shape(user), Is.True);
            Assert.That(combat.PrintedSkills["Athletics"], Is.EqualTo(9));
            Build(user, new CFCharacterBuildData(), "Human");
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(user);
            Assert.That(options.VulpineScamper, Is.False);
            Assert.That(options.QuickDisguise, Is.False);
            Assert.That(options.IntimidatingGlare, Is.False);
        });
    }
}
