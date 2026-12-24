using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.Administration.Managers;
using Content.Server.CF.Character;
using Content.Server.CF.GameMaster;
using Content.Server.EUI;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Content.Shared.CF.Party;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>The GM panel's server window: only an admin is heard, and the chosen character stays in view.</summary>
[TestFixture]
[TestOf(typeof(CFGameMasterEui))]
public sealed class CFGameMasterEuiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private CFDevMap _map = default!;

    private EntityUid Hero(int x)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(x, 0));
        var build = new CFCharacterBuildData
        {
            Background = "cf-background-acrobat",
            Class = "Fighter",
            ClassChoices = new() { "FighterStrength", "FighterAthletics" },
        };
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        return hero;
    }

    private CFGameMasterEui Open()
    {
        var eui = new CFGameMasterEui();
        Server.ResolveDependency<EuiManager>().OpenEui(eui, Pair.Player!);
        return eui;
    }

    private int Xp(EntityUid hero) => SEntMan.GetComponent<CFExperienceComponent>(hero).Xp;

    [Test]
    public async Task ANonAdminIsIgnored()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var eui = Open();
            Server.ResolveDependency<IAdminManager>().DeAdmin(Pair.Player!);

            eui.HandleMessage(new CFGmGiveXpMessage(SEntMan.GetNetEntity(hero), 100, false));
            Assert.That(Xp(hero), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task AnAdminGivesThroughThePanel()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var eui = Open();

            eui.HandleMessage(new CFGmGiveXpMessage(SEntMan.GetNetEntity(hero), 100, false));
            Assert.That(Xp(hero), Is.EqualTo(100));
            var state = (CFGameMasterEuiState) eui.GetNewState();
            Assert.That(state.Notice, Is.Not.Null.And.Not.Empty, "The GM is told what happened.");
            Assert.That(state.Players, Has.Count.EqualTo(1));
            eui.Close();
        });
    }

    [Test]
    public async Task SelectingKeepsTheCharacterInView()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var eui = Open();

            eui.HandleMessage(new CFGmSelectMessage(SEntMan.GetNetEntity(hero)));
            Assert.That(eui.Watched, Is.EqualTo(hero));
            Assert.That(((CFGameMasterEuiState) eui.GetNewState()).Selected, Is.EqualTo(SEntMan.GetNetEntity(hero)));

            eui.Close();
            Assert.That(eui.Watched, Is.Null, "Closing lets the character go.");
        });
    }

    [Test]
    public async Task ADeletedSelectionClears()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFGameMasterEui eui = default!;
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            eui = Open();
            eui.HandleMessage(new CFGmSelectMessage(SEntMan.GetNetEntity(hero)));
            SEntMan.DeleteEntity(hero);
        });

        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var state = (CFGameMasterEuiState) eui.GetNewState();
            Assert.That(state.Selected, Is.Null);
            Assert.That(eui.Watched, Is.Null);
            Assert.That(state.Players, Is.Empty);
            eui.Close();
        });
    }

    [Test]
    public async Task AForgedTargetIsIgnored()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var dummy = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(0, 0));
            var eui = Open();
            var net = SEntMan.GetNetEntity(dummy);

            Assert.DoesNotThrow(() =>
            {
                eui.HandleMessage(new CFGmGiveXpMessage(net, 100, false));
                eui.HandleMessage(new CFGmGiveCoinsMessage(net, 100));
                eui.HandleMessage(new CFGmGrantSpellMessage(net, "Light"));
                eui.HandleMessage(new CFGmSelectMessage(net));
                eui.HandleMessage(new CFGmGiveXpMessage(new NetEntity(999999), 100, false));
            });
            Assert.That(eui.Watched, Is.Null, "A dummy is not a character to watch.");
            Assert.That(SEntMan.HasComponent<CFExperienceComponent>(dummy), Is.False);
            eui.Close();
        });
    }

    [Test]
    public async Task AnApplyWithNoBuildIsIgnored()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(0);
            var eui = Open();
            var net = SEntMan.GetNetEntity(hero);
            Assert.DoesNotThrow(() =>
            {
                eui.HandleMessage(new CFGmApplyBuildMessage(net, null!, "Human"));
                eui.HandleMessage(new CFGmApplyBuildMessage(net, new CFCharacterBuildData(), null!));
            }, "A forged message with no build or species is dropped.");
            eui.Close();
        });
    }

    [Test]
    public async Task AnsweringFromTheConsoleRefreshesOpenPanels()
    {
        await Server.WaitAssertion(() =>
        {
            var gm = SEntMan.System<CFGameMasterSystem>();
            var fired = 0;
            void Count() => fired++;
            gm.Changed += Count;
            Server.ResolveDependency<Robust.Server.Console.IServerConsoleHost>().ExecuteCommand("cfretrain decline 987654");
            gm.Changed -= Count;
            Assert.That(fired, Is.GreaterThan(0), "cfretrain tells open panels to look again.");
        });
    }

    [Test]
    public async Task ClosedWindowsAreNotKeptByTheCommand()
    {
        await Server.WaitAssertion(() =>
        {
            var command = new CFGameMasterCommand();
            IoCManager.InjectDependencies(command);
            var eui = Open();
            command.Remember(Pair.Player!, eui);
            eui.Close();
            Assert.That(command.OpenCount, Is.EqualTo(0));
        });
    }
}
