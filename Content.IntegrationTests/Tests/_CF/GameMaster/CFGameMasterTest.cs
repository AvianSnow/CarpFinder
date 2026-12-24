using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.GameMaster;
using Content.Shared.CF.Character;
using Content.Shared.CF.Party;
using Content.Shared.CF.Shop;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>
/// The GM panel's list of player characters, its gifts of XP and coins, and its answers to retraining requests.
/// </summary>
[TestFixture]
[TestOf(typeof(CFGameMasterSystem))]
public sealed class CFGameMasterTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;

    private CFGameMasterSystem Gm => SEntMan.System<CFGameMasterSystem>();
    private CFExperienceSystem Experience => SEntMan.System<CFExperienceSystem>();

    /// <summary>A level 1 Fighter, as a player's would be.</summary>
    private EntityUid Hero(string name, int x)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(x, 0));
        var build = new CFCharacterBuildData
        {
            Class = "Fighter",
            ClassTrainedSkills = new() { "Athletics" },
            SkillIncreaseLevel3 = "Athletics",
        };
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        SEntMan.System<MetaDataSystem>().SetEntityName(hero, name);
        return hero;
    }

    private int Xp(EntityUid hero) => SEntMan.GetComponent<CFExperienceComponent>(hero).Xp;

    [Test]
    public async Task RowsListEveryPlayerCharacterOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mira = Hero("Mira", 0);
            Hero("Brakka", 1);
            SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(2, 0));
            Experience.AddXpAndLevelUp(mira, 2 * CFExperienceComponent.XpPerLevel + 450);

            var rows = Gm.Rows();

            Assert.That(rows.Select(r => r.Name), Is.EqualTo(new[] { "Brakka", "Mira" }), "Sorted by name, no dummy.");
            var row = rows.Single(r => r.Name == "Mira");
            Assert.Multiple(() =>
            {
                Assert.That(row.Level, Is.EqualTo(3));
                Assert.That(row.TotalXp, Is.EqualTo(2450));
                Assert.That(row.Class, Is.EqualTo("Fighter"));
                Assert.That(row.Ancestry, Is.EqualTo("Human"));
                Assert.That(row.Request, Is.Null);
            });
        });
    }

    [Test]
    public async Task GiveXpToOneAndToTheParty()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mira = Hero("Mira", 0);
            var brakka = Hero("Brakka", 1);

            Assert.That(Gm.GiveXp(mira, 100, party: false), Is.EqualTo(1));
            Assert.That(Xp(mira), Is.EqualTo(100));
            Assert.That(Xp(brakka), Is.EqualTo(0));

            var parties = SEntMan.System<CFPartySystem>();
            parties.Join(mira, "TestCompany");
            parties.Join(brakka, "TestCompany");
            Assert.That(Gm.GiveXp(mira, 50, party: true), Is.EqualTo(2));
            Assert.That(Xp(mira), Is.EqualTo(150));
            Assert.That(Xp(brakka), Is.EqualTo(50));

            Gm.GiveXp(brakka, 999999, party: false);
            Assert.That(Xp(brakka), Is.EqualTo(50 + 10000), "Capped.");
            Assert.That(Gm.GiveXp(brakka, -10, party: false), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GiveCoinsPutsThemOnTheCharacter()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mira = Hero("Mira", 0);
            var wallets = SEntMan.System<CFWalletSystem>();
            var before = wallets.Carried(mira);

            Assert.That(Gm.GiveCoins(mira, 520), Is.True);
            Assert.That(wallets.Carried(mira), Is.EqualTo(before + 520));
            Assert.That(Gm.GiveCoins(mira, 0), Is.False);
        });
    }

    [Test]
    public async Task GiveToANonCharacterDoesNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var dummy = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(0, 0));
            Assert.That(Gm.IsCharacter(dummy), Is.False);
            Assert.That(Gm.GiveXp(dummy, 100, party: false), Is.EqualTo(0));
            Assert.That(Gm.GiveCoins(dummy, 100), Is.False);
        });
    }

    [Test]
    public async Task ApprovingTwiceAppliesOnce()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mira = Hero("Mira", 0);
            Experience.AddXpAndLevelUp(mira, 2 * CFExperienceComponent.XpPerLevel);
            Assert.That(Experience.RequestChange(mira, 3, CFLevelSlot.SkillIncrease, "Nature"));

            var request = Gm.Rows().Single().Request;
            Assert.That(request, Is.Not.Null);
            Assert.That(request!.From, Is.EqualTo("Athletics"));
            Assert.That(request.To, Is.EqualTo("Nature"));

            var first = Gm.Resolve(request.Number, approve: true);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(mira);
            Assert.That(xp.SkillIncreaseLevel3, Is.EqualTo("Nature"), first);

            var second = Gm.Resolve(request.Number, approve: true);
            Assert.That(second, Is.EqualTo(Server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("cf-retrain-unknown")));
            Assert.That(xp.SkillIncreaseLevel3, Is.EqualTo("Nature"));
            Assert.That(Gm.Rows().Single().Request, Is.Null);
        });
    }
}
