using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Planet;
using Content.Shared.CCVar;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Airship;
using Content.Shared.CF.Quests;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Planet;

/// <summary>An airship stays in hyperspace while the world it flies to builds, up to a cap.</summary>
[TestFixture]
[TestOf(typeof(CFVoyageArrivalSystem))]
public sealed class CFVoyageArrivalTest : GameTest
{
    private static readonly ResPath Ship = new("/Maps/_CF/Airships/CFTestAirship.yml");

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public void TheHoldEndsAtItsCap()
    {
        var max = TimeSpan.FromSeconds(120);
        Assert.Multiple(() =>
        {
            Assert.That(CFVoyageArrivalSystem.ShouldHold(true, TimeSpan.FromSeconds(119), max), Is.True);
            Assert.That(CFVoyageArrivalSystem.ShouldHold(true, TimeSpan.FromSeconds(120), max), Is.False);
            Assert.That(CFVoyageArrivalSystem.ShouldHold(false, TimeSpan.Zero, max), Is.False);
        });
    }

    private async Task<(EntityUid Navigator, EntityUid Ship)> Depart()
    {
        EntityUid navigator = default;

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

            var pick = new CFAirshipNavigatorPickMessage("AbandonedHamlet")
            {
                Actor = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(navigator).Coordinates)
            };
            SEntMan.EventBus.RaiseLocalEvent(navigator, pick);
        });

        return (navigator, SEntMan.GetComponent<TransformComponent>(navigator).GridUid!.Value);
    }

    [Test]
    public async Task TheShipArrivesOnABuiltWorld()
    {
        var (navigator, ship) = await Depart();
        var planet = SEntMan.System<CFPlanetBelowSystem>();
        var held = false;

        for (var i = 0; i < 1200; i++)
        {
            var landed = false;
            await Server.WaitPost(() =>
            {
                var nav = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);

                // Slow the building right down, so the world is certainly still busy while the ship travels.
                if (nav.Planet is { } p && SEntMan.TryGetComponent(p, out CFPlanetBelowComponent below))
                    below.BuildBudgetMs = 0.0001f;

                if (SEntMan.HasComponent<CFHeldInFtlComponent>(ship))
                    held = true;

                landed = nav.Voyage == CFVoyage.Landed;
            });
            if (landed)
                break;

            await Pair.RunTicksSync(1);
        }

        await Server.WaitAssertion(() =>
        {
            var nav = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
            Assert.That(nav.Voyage, Is.EqualTo(CFVoyage.Landed));
            Assert.That(held, Is.True, "The ship was held in hyperspace while the world built.");
            var below = SEntMan.GetComponent<CFPlanetBelowComponent>(nav.Planet!.Value);
            Assert.That(planet.Busy(below), Is.False, "The world is built when the ship lands.");
        });
    }

    [Test]
    public async Task AWorldThatNeverFinishesDoesNotHoldTheShipForEver()
    {
        var (navigator, ship) = await Depart();
        var gaveUp = false;
        EntityUid? surface = null;
        CFPlanetBelowComponent below = null;

        for (var i = 0; i < 1200 && !gaveUp; i++)
        {
            await Server.WaitPost(() =>
            {
                var nav = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator);
                if (below == null && SEntMan.TryGetComponent(ship, out FTLComponent ftl) && ftl.State == FTLState.Travelling &&
                    nav.Planet is { } p && SEntMan.TryGetComponent(p, out below))
                {
                    // Freeze the world: its queue never empties.
                    surface = below.SurfaceMap;
                    below.SurfaceMap = null;
                }

                if (below != null && SEntMan.TryGetComponent(ship, out CFHeldInFtlComponent held))
                {
                    if (held.GaveUp)
                        gaveUp = true;
                    else if (held.Since > TimeSpan.Zero)
                        held.Since -= CFVoyageArrivalSystem.MaxHold + TimeSpan.FromSeconds(1);
                }
            });
            await Pair.RunTicksSync(1);
        }

        Assert.That(gaveUp, Is.True, "The hold ended at its cap.");

        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<CFPlanetBelowSystem>().Busy(below!), Is.True, "The world was still unbuilt.");
            below!.SurfaceMap = surface;
        });

        await TickUntilLanded(navigator);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage, Is.EqualTo(CFVoyage.Landed),
                "The ship left hyperspace and arrived."));
    }

    private async Task TickUntilLanded(EntityUid navigator)
    {
        for (var i = 0; i < 1200; i++)
        {
            var landed = false;
            await Server.WaitPost(() =>
                landed = SEntMan.GetComponent<CFAirshipNavigatorComponent>(navigator).Voyage == CFVoyage.Landed);
            if (landed)
                return;

            await Pair.RunTicksSync(5);
        }
    }
}
