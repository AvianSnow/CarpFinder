using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.GameMaster;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>Editing a character's build from the GM panel: it goes back to level 1 and keeps every XP it had.</summary>
[TestFixture]
public sealed class CFGameMasterEditTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private CFDevMap _map = default!;

    private CFGameMasterSystem Gm => SEntMan.System<CFGameMasterSystem>();
    private CFExperienceSystem Experience => SEntMan.System<CFExperienceSystem>();

    private static CFCharacterBuildData FighterBuild()
    {
        return new CFCharacterBuildData
        {
            Background = "cf-background-acrobat",
            Class = "Fighter",
            ClassChoices = new() { "FighterStrength", "FighterAthletics" },
            ClassFeat = "CFCombatAssessmentFighter",
        };
    }

    private EntityUid Hero(int x)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(x, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(FighterBuild()));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        return hero;
    }

    private CFCharacterBuildData Build(EntityUid hero) => SEntMan.GetComponent<CFExperienceComponent>(hero).Build!;

    private bool HasAction(EntityUid hero, string prototype)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Any(action => SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == prototype);
    }

    [Test]
    public async Task AnEditKeepsTheTotalXp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            Experience.AddXpAndLevelUp(hero, 2 * CFExperienceComponent.XpPerLevel + 450);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(3));

            var edited = Build(hero).Clone();
            edited.Background = "cf-background-acolyte";

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            var xp = SEntMan.GetComponent<CFExperienceComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(body, Is.EqualTo(hero), "The same ancestry keeps the same body.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(body).Level, Is.EqualTo(1));
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(body).BackgroundId, Is.EqualTo("cf-background-acolyte"));
                Assert.That(xp.Xp, Is.EqualTo(2450), "Every XP comes back, so the levels can be taken again.");
                Assert.That(xp.CanLevelUp(1), Is.True);
            });
        });
    }

    [Test]
    public async Task AClassChangeClearsClassPicksAndApplies()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            Assert.That(HasAction(hero, "CFActCombatAssessment"), Is.True, "The Fighter feat gave its action.");

            var edited = Build(hero).Clone();
            edited.Class = "Wizard";
            edited.ClassChoices = new() { "SchoolBattleMagic", "ThesisSpellBlending" };

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(body).ClassId, Is.EqualTo("Wizard"));
                Assert.That(Build(body).ClassFeat, Is.Null, "The Fighter's feat does not stay on a Wizard.");
                Assert.That(HasAction(body, "CFActCombatAssessment"), Is.False);
            });
        });
    }

    [Test]
    public async Task AnIncompleteClassChangeIsRefused()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var edited = Build(hero).Clone();
            edited.Class = "Wizard";

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out _), Is.EqualTo(CFGmEditResult.Incomplete));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).ClassId, Is.EqualTo("Fighter"));
        });
    }

    [Test]
    public async Task ADyingCharacterIsNotEdited()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp = 0;

            var edited = Build(hero).Clone();
            edited.Background = "cf-background-acolyte";

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out _), Is.EqualTo(CFGmEditResult.CannotReset));
            Assert.That(Build(hero).Background?.Id, Is.EqualTo("cf-background-acrobat"), "The build is untouched.");
        });
    }

    [Test]
    public async Task ADummyIsNotEdited()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var dummy = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(0, 0));
            Assert.That(Gm.TryApplyBuild(dummy, FighterBuild(), "Human", out _), Is.EqualTo(CFGmEditResult.NotACharacter));
        });
    }
}
