using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.GameMaster;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>What the final review of the GM panel found: what an edit or a new body must not lose, double or undo.</summary>
[TestFixture]
public sealed class CFGameMasterReviewTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private CFDevMap _map = default!;

    private CFGameMasterSystem Gm => SEntMan.System<CFGameMasterSystem>();

    private EntityUid Hero(CFCharacterBuildData build)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        return hero;
    }

    private static CFCharacterBuildData Fighter() => new()
    {
        Background = "cf-background-acrobat",
        Class = "Fighter",
        ClassChoices = new() { "FighterStrength", "FighterAthletics" },
        ClassTrainedSkills = new() { "Athletics" },
    };

    private CFCharacterBuildData Build(EntityUid hero) => SEntMan.GetComponent<CFExperienceComponent>(hero).Build!;

    /// <summary>How many of one prototype there are anywhere, carried or on the floor.</summary>
    private int Count(string prototype)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype && meta.EntityLifeStage < EntityLifeStage.Terminating)
                count++;
        }

        return count;
    }

    [Test]
    public async Task OnlyTheFieldsThePanelEditsAreApplied()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            var stale = Build(hero).Clone();

            // The player retrains after the GM opened the tab.
            Build(hero).SkillIncreaseLevel3 = "Nature";

            stale.Background = "cf-background-acolyte";
            stale.SkillIncreaseLevel3 = "Athletics";
            Assert.That(Gm.TryApplyBuild(hero, stale, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.Multiple(() =>
            {
                Assert.That(Build(body).Background?.Id, Is.EqualTo("cf-background-acolyte"), "The GM's change lands.");
                Assert.That(Build(body).SkillIncreaseLevel3, Is.EqualTo("Nature"), "What the panel does not edit stays as the server has it.");
            });
        });
    }

    [Test]
    public async Task ADeadCharacterIsNotEdited()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            SEntMan.System<MobStateSystem>().ChangeMobState(hero, MobState.Dead);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.GreaterThan(0), "Dead from stock damage, Hit Points full.");

            var edited = Build(hero).Clone();
            edited.Background = "cf-background-acolyte";
            Assert.That(Gm.TryApplyBuild(hero, edited, "CF-Elf", out var body), Is.EqualTo(CFGmEditResult.CannotReset));
            Assert.That(body, Is.EqualTo(hero), "No new body for the dead.");
        });
    }

    [Test]
    public async Task ANewBodyDoesNotDoubleClassItems()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(new CFCharacterBuildData
            {
                Background = "cf-background-acrobat",
                Class = "Bard",
                ClassChoices = new() { "MuseMaestro" },
            });
            Assert.That(Count("CFVirtuosoLute"), Is.EqualTo(1), "The Bard is given a lute.");

            Assert.That(Gm.TryApplyBuild(hero, Build(hero).Clone(), "CF-Elf", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.That(Count("CFVirtuosoLute"), Is.EqualTo(1), "The lute comes along, and no second one is made.");
        });
    }

    [Test]
    public async Task ANewBodyKeepsFactionHeroPointsAndLeadership()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            SEntMan.EnsureComponent<CFFactionComponent>(hero).Faction = "Villain";
            SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            var parties = SEntMan.System<CFPartySystem>();
            parties.Join(hero, "Mira's Company");
            SEntMan.GetComponent<CFPartyComponent>(hero).Leader = true;

            Assert.That(Gm.TryApplyBuild(hero, Build(hero).Clone(), "CF-Elf", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFFactionComponent>(body).Faction.Id, Is.EqualTo("Villain"));
                Assert.That(SEntMan.HasComponent<CFHeroPointsComponent>(body), Is.True);
                Assert.That(parties.PartyOf(body), Is.EqualTo("Mira's Company"));
                Assert.That(SEntMan.GetComponent<CFPartyComponent>(body).Leader, Is.True, "Still the party's leader.");
            });
        });
    }

    [Test]
    public async Task AnEditKeepsHeroPoints()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            SEntMan.EnsureComponent<CFHeroPointsComponent>(hero);
            var edited = Build(hero).Clone();
            edited.Background = "cf-background-acolyte";

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.That(SEntMan.HasComponent<CFHeroPointsComponent>(body), Is.True);
        });
    }

    [Test]
    public async Task AClassChangeKeepsSkillPicksThatStillFit()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            var edited = Build(hero).Clone();
            edited.Class = "Wizard";
            edited.ClassChoices = new() { "SchoolBattleMagic", "ThesisSpellBlending" };

            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.That(Build(body).ClassTrainedSkills.Select(s => s.Id), Does.Contain("Athletics"),
                "Nobody can pick class skills again in the round, so they are not thrown away.");
        });
    }
}
