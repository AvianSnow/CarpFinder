using Content.Shared.CF.Airship;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Quests;
using Content.Shared.CCVar;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Quests;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>
/// A quest taken on a board shows on the airship's navigator beside its adventure, and when its taker sets course
/// there, its objective is waiting in the world that is built.
/// </summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestVoyageTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFQuestVoyageTestHuman
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience
";

    [Test]
    public async Task ATakenQuestWaitsInItsAdventure()
    {
        EntityUid navigator = default;
        EntityUid taker = default;
        CFQuestEntry entry = default!;

        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.FTLStartupTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLTravelTime, 1f);
            Server.CfgMan.SetCVar(CCVars.FTLArrivalTime, 0.5f);
            Server.CfgMan.SetCVar(CCVars.FTLCooldown, 0.5f);

            SEntMan.System<SharedMapSystem>().CreateMap(out var mapId);
            Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var grid));
            var query = SEntMan.AllEntityQueryEnumerator<CFAirshipNavigatorComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid!.Value)
                    navigator = uid;
            }

            taker = SEntMan.SpawnAttachedTo("CFQuestVoyageTestHuman", SEntMan.GetComponent<TransformComponent>(navigator).Coordinates);
            var boardUid = SEntMan.SpawnAttachedTo("CFQuestBoard", SEntMan.GetComponent<TransformComponent>(navigator).Coordinates);
            var board = new Entity<CFQuestBoardComponent>(boardUid, SEntMan.GetComponent<CFQuestBoardComponent>(boardUid));
            board.Comp.Pool = new() { "LetterToTheHermit" };
            board.Comp.Posted = 1;
            board.Comp.Quests.Clear();
            var quests = SEntMan.System<CFQuestBoardSystem>();
            quests.Fill(board);
            entry = board.Comp.Quests[0];
            Assert.That(quests.TryTake(board, taker, entry.Id));

            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().TryGetUiState<CFAirshipNavigatorState>(navigator,
                CFAirshipNavigatorUiKey.Key, out var state), "The navigator has a state.");
            Assert.That(state!.Quests.Select(q => q.Adventure.Id), Is.EqualTo(new[] { "Wolfwood" }),
                "The navigator shows the quest beside its adventure.");

            var pick = new CFAirshipNavigatorPickMessage("Wolfwood") { Actor = taker };
            SEntMan.EventBus.RaiseLocalEvent(navigator, pick);
        });

        for (var i = 0; i < 600; i++)
        {
            var landed = false;
            await Server.WaitPost(() =>
                landed = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage == CFVoyage.Landed);
            if (landed)
                break;

            await Pair.RunTicksSync(5);
        }

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            Assert.That(comp.Voyage, Is.EqualTo(CFVoyage.Landed), "The airship reached Wolfwood.");
            var floors = SEntMan.GetComponent<CFZMapNetworkComponent>(comp.Network!.Value).ZLevelByEntity.Keys.ToHashSet();

            var stones = 0;
            var query = SEntMan.AllEntityQueryEnumerator<CFQuestTargetComponent, TransformComponent>();
            while (query.MoveNext(out _, out var target, out var xform))
            {
                if (target.EntryId == entry.Id && xform.MapUid is { } map && floors.Contains(map))
                    stones++;
            }

            Assert.That(stones, Is.EqualTo(1), "The hermit's waystone stands in the world built for the voyage.");
            Assert.That(entry.PlacedOn, Is.EqualTo(comp.Planet), "The quest knows which world it was put in.");
        });
    }
}
