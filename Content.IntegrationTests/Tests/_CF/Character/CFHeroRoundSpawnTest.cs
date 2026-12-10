using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Preferences;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// A premade hero who joins a real round, through the lobby and the game ticker, carries every item of its gear: in a
/// hand, worn, or in the bag, and nothing of it is left behind. A shield is held.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPremadeHeroes))]
public sealed class CFHeroRoundSpawnTest : GameTest
{
    private const string Map = "CFHeroRoundSpawnTestMap";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            CFAdventurer: [ -1, -1 ]
";

    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true, Dirty = true };

    private static IEnumerable<string> Heroes() => CFPremadeHeroTest.Iconics;

    [Test]
    [TestCaseSource(nameof(Heroes))]
    public async Task AHeroJoiningARoundCarriesAllItsGear(string id)
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, Map);
        var ticker = Server.System<ServerGameTicker>();
        var user = Client.User!.Value;

        CFPremadeHeroPrototype hero = default!;
        await Server.WaitPost(() =>
        {
            hero = Server.ProtoMan.Index<CFPremadeHeroPrototype>(id);
            var profile = CFPremadeHeroes.CreateProfile(Server.ProtoMan, Server.ResolveDependency<MarkingManager>(), hero);
            Server.ResolveDependency<IServerPreferencesManager>().SetProfile(user, 0, profile).Wait();
        });

        ticker.ToggleReadyAll(true);
        await Server.WaitPost(() => ticker.StartRound());
        await RunTicksSync(10);

        var problems = new List<string>();
        await Server.WaitPost(() =>
        {
            Assert.That(ticker.PlayerGameStatuses[user], Is.EqualTo(PlayerGameStatus.JoinedGame));
            var mob = Server.PlayerMan.SessionsDict[user].AttachedEntity!.Value;
            var hands = SEntMan.System<SharedHandsSystem>();

            var wanted = new Dictionary<string, int>();
            foreach (var gearId in hero.Gear)
            {
                var gear = Server.ProtoMan.Index(gearId);
                foreach (var item in gear.Inhand.Concat(gear.Equipment.Values).Concat(gear.Storage.Values.SelectMany(list => list)))
                {
                    wanted[item.Id] = wanted.GetValueOrDefault(item.Id) + 1;
                }
            }

            var carried = new Dictionary<string, int>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out _))
            {
                if (meta.EntityPrototype?.ID is not { } proto || !wanted.ContainsKey(proto))
                    continue;

                if (CarriedBy(uid, mob))
                    carried[proto] = carried.GetValueOrDefault(proto) + 1;
                else
                    problems.Add($"{proto} is not carried (parent {SEntMan.ToPrettyString(SEntMan.GetComponent<TransformComponent>(uid).ParentUid)})");
            }

            foreach (var (item, count) in wanted)
            {
                if (carried.GetValueOrDefault(item) < count)
                    problems.Add($"{item}: {carried.GetValueOrDefault(item)} of {count} carried");
            }

            // A shield is held, not hung on the neck where the HUD does not show it.
            var shields = SEntMan.EntityQueryEnumerator<CFShieldComponent, TransformComponent>();
            while (shields.MoveNext(out var shield, out _, out _))
            {
                if (CarriedBy(shield, mob) && !hands.IsHolding(mob, shield))
                    problems.Add($"{SEntMan.ToPrettyString(shield)} is carried but not held");
            }
        });

        await Server.WaitPost(() => ticker.RestartRound());
        Assert.That(problems, Is.Empty, $"{id} joined a round without all its gear.");
    }

    /// <summary>Whether the item sits on the mob: in a hand, a worn slot, or something worn, however deep.</summary>
    private bool CarriedBy(EntityUid item, EntityUid mob)
    {
        var parent = SEntMan.GetComponent<TransformComponent>(item).ParentUid;
        for (var depth = 0; depth < 8 && parent.IsValid(); depth++)
        {
            if (parent == mob)
                return true;

            parent = SEntMan.GetComponent<TransformComponent>(parent).ParentUid;
        }

        return false;
    }
}
