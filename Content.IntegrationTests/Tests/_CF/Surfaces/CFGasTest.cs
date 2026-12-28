using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.Outdoors;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Combat;
using Content.Server.CF.GOAP;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Outdoors;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Surfaces;

/// <summary>
/// Smoke, steam and toxic breath over the floor, and being wet. Values are read on the server and asserted on the test's
/// own thread, so a failure on a reused pair keeps its message.
/// </summary>
[TestFixture]
[TestOf(typeof(CFSurfaceReactionSystem))]
[TestOf(typeof(CFWetSystem))]
public sealed class CFGasTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 6, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGasTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 1000
    currentHp: 1000
    printedFortitude: -60
    printedReflex: -60
    printedWill: -60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFMobJuvenileHornedDragon
  id: CFGasTestSpewer
  components:
  - type: ActionGrant
    actions:
    - CFActToxicSpew
";

    private CFDevMap _map = default!;

    private CFSurfaceReactionSystem Surfaces => SEntMan.System<CFSurfaceReactionSystem>();
    private CFWetSystem Wet => SEntMan.System<CFWetSystem>();
    private Entity<MapGridComponent> Grid => (_map.Grid, SEntMan.GetComponent<MapGridComponent>(_map.Grid));

    private Vector2i Tile(int x) => SEntMan.System<SharedMapSystem>().TileIndicesFor(Grid.Owner, Grid.Comp, _map.Local(x, 0));

    private EntityUid Hero(int x) => SEntMan.SpawnAttachedTo("CFGasTestHero", _map.Local(x, 0));

    private int Lost(EntityUid uid) => 1000 - SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private bool IsWet(EntityUid uid) => SEntMan.HasComponent<CFWetComponent>(uid);

    private void Touch(int x, string element) => Surfaces.Touch(Grid, Tile(x), element, null);

    private void Spill(int x, string reagent, int units)
    {
        SEntMan.System<SharedPuddleSystem>().TrySpillAt(_map.Local(x, 0), new Solution(reagent, FixedPoint2.New(units)), out _, sound: false);
    }

    private IEnumerable<EntityUid> On(int x)
    {
        var found = new List<EntityUid>();
        var anchored = SEntMan.System<SharedMapSystem>().GetAnchoredEntities(Grid.Owner, Grid.Comp, Tile(x));
        while (anchored.MoveNext(out var uid))
        {
            found.Add(uid.Value);
        }

        return found;
    }

    private float Amount(int x, string reagent)
    {
        return On(x).Where(uid => SEntMan.HasComponent<PuddleComponent>(uid))
            .Sum(uid => SEntMan.System<CFSurfaceLiquidSystem>().Amount(uid, reagent).Float());
    }

    private bool HasGas(int x, string gas)
    {
        return On(x).Any(uid => SEntMan.TryGetComponent(uid, out CFGasTileComponent comp) && comp.Gas.Id == gas);
    }

    private int CountGas()
    {
        return SEntMan.EntityQuery<CFGasTileComponent>(true).Count();
    }

    private bool Hidden(EntityUid observer, EntityUid target) => SEntMan.System<CFLightSystem>().AirConceals(observer, target);

    private async Task Load() => _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);

    [Test]
    public async Task FireBoilsWaterIntoSteamThatSoaks()
    {
        await Load();
        EntityUid inside = default;
        EntityUid outside = default;
        var left = 0f;
        var steam = false;
        await Server.WaitPost(() =>
        {
            Spill(1, "Water", 20);
            inside = Hero(1);
            outside = Hero(4);
            Touch(1, "Fire");
            left = Amount(1, "Water");
            steam = HasGas(1, "CFSteam");
        });

        await RunSeconds(1f);
        var wet = (false, false);
        await Server.WaitPost(() => wet = (IsWet(inside), IsWet(outside)));
        await RunSeconds(13f);
        var gone = false;
        await Server.WaitPost(() => gone = !HasGas(1, "CFSteam"));
        Assert.Multiple(() =>
        {
            Assert.That(left, Is.EqualTo(5f).Within(0.1f), "15 units boil off.");
            Assert.That(steam, "And hang there as steam.");
            Assert.That(wet, Is.EqualTo((true, false)));
            Assert.That(gone, "Steam does not last.");
        });
    }

    [Test]
    public async Task WaterOnABurningFloorMakesSteam()
    {
        await Load();
        var steam = false;
        await Server.WaitPost(() =>
        {
            Spill(1, "CFGrease", 15);
            Touch(1, "Fire");
            Spill(1, "Water", 20);
            steam = HasGas(1, "CFSteam");
        });

        Assert.That(steam);
    }

    /// <summary>Condensed gas is ordinary liquid: it joins the puddle and reacts there.</summary>
    [Test]
    public async Task ColdTurnsGasToLiquidThatMixes()
    {
        await Load();
        var steam = true;
        var water = 0f;
        var acid = 0f;
        await Server.WaitPost(() =>
        {
            Surfaces.Release(Grid, Tile(1), "CFSteam");
            Touch(1, "Cold");
            steam = HasGas(1, "CFSteam");
            water = Amount(1, "Water");

            Spill(3, "CFAcid", 15);
            Surfaces.Release(Grid, Tile(3), "CFSteam");
            Touch(3, "Cold");
            acid = Amount(3, "CFAcid");
        });

        Assert.Multiple(() =>
        {
            Assert.That(steam, Is.False);
            Assert.That(water, Is.EqualTo(5f).Within(0.1f));
            Assert.That(acid, Is.EqualTo(10f).Within(0.1f), "Five units of water wash away five of acid.");
        });
    }

    [Test]
    public async Task SteamWashesPoisonOutOfTheAir()
    {
        await Load();
        var count = -1;
        await Server.WaitPost(() =>
        {
            Surfaces.Release(Grid, Tile(1), "CFToxicGas");
            Surfaces.Release(Grid, Tile(1), "CFSteam");
            count = CountGas();
        });

        Assert.That(count, Is.Zero, "They cancel out.");
    }

    [Test]
    public async Task FireFlashesThroughAToxicCloudOnce()
    {
        await Load();
        EntityUid inside = default;
        EntityUid outside = default;
        var gas = -1;
        var lost = 0;
        var spared = -1;
        await Server.WaitPost(() =>
        {
            for (var x = 0; x <= 2; x++)
            {
                Surfaces.Release(Grid, Tile(x), "CFToxicGas");
            }

            inside = Hero(2);
            outside = Hero(5);
            Touch(0, "Fire");
            gas = CountGas();
            lost = Lost(inside);
            spared = Lost(outside);
        });

        Assert.Multiple(() =>
        {
            Assert.That(gas, Is.Zero, "All of it burns.");
            Assert.That(lost, Is.InRange(2, 24), "2d6, doubled at worst, and only once.");
            Assert.That(spared, Is.Zero);
        });
    }

    [Test]
    public async Task ABurningFloorSetsOffGasThatDriftsOverIt()
    {
        await Load();
        await Server.WaitPost(() =>
        {
            Spill(1, "CFGrease", 15);
            Touch(1, "Fire");
            Surfaces.Release(Grid, Tile(1), "CFToxicGas");
        });

        await RunSeconds(1f);
        var gas = true;
        await Server.WaitPost(() => gas = HasGas(1, "CFToxicGas"));
        Assert.That(gas, Is.False);
    }

    /// <summary>A breath is a gas like any other: it poisons, then fire takes the whole cloud.</summary>
    [Test]
    public async Task ABreathBurnsAwayInFire()
    {
        await Load();
        EntityUid hero = default;
        var breathed = false;
        await Server.WaitPost(() =>
        {
            var spewer = SEntMan.SpawnAttachedTo("CFGasTestSpewer", _map.Local(0, 0));
            SEntMan.RemoveComponent<CFGOAPComponent>(spewer);
            hero = Hero(3);
            var breaths = SEntMan.System<CFBreathWeaponSystem>();
            breaths.TryGetBreath(spewer, out var breath);
            breathed = breaths.TryBreathe(spewer, breath!.Value, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(hero));
        });

        await RunSeconds(1.5f);
        var poisoned = 0;
        var puddles = 0f;
        var before = false;
        await Server.WaitPost(() =>
        {
            poisoned = Lost(hero);
            puddles = Amount(3, "CFToxicSpew");
            before = HasGas(3, "CFToxicGas");
            Touch(3, "Fire");
        });

        await Server.WaitRunTicks(2);
        var burnt = 0;
        var clouds = -1;
        await Server.WaitPost(() =>
        {
            burnt = Lost(hero) - poisoned;
            clouds = SEntMan.EntityQuery<CFBreathCloudComponent>(true).Count();
        });

        Assert.Multiple(() =>
        {
            Assert.That(breathed);
            Assert.That(before, "The cloud reached the hero.");
            Assert.That(poisoned, Is.InRange(5, 60));
            Assert.That(burnt, Is.InRange(2, 24));
            Assert.That(clouds, Is.Zero);
        });
    }

    [Test]
    public async Task ASmokeBallHidesEveryoneInItUntilTheWind()
    {
        await Load();
        EntityUid inside = default;
        EntityUid outside = default;
        var clear = true;
        var thrown = (false, false);
        await Server.WaitPost(() =>
        {
            inside = Hero(1);
            outside = Hero(5);
            clear = !Hidden(outside, inside);
            var ball = SEntMan.SpawnAttachedTo("CFSmokeBallLesser", _map.Local(1, 0));
            SEntMan.System<CFShatterSystem>().Shatter((ball, SEntMan.GetComponent<CFShatterComponent>(ball)), outside);
            thrown = (Hidden(outside, inside), Hidden(inside, outside));
        });

        await RunSeconds(50f);
        var still = false;
        var blown = true;
        await Server.WaitPost(() =>
        {
            still = Hidden(outside, inside);
            Surfaces.Blow(Grid, Tile(1));
            blown = !Hidden(outside, inside);
        });

        await RunSeconds(12f);
        var left = -1;
        await Server.WaitPost(() => left = CountGas());
        Assert.Multiple(() =>
        {
            Assert.That(clear, "Nothing in the air to begin with.");
            Assert.That(thrown, Is.EqualTo((true, true)), "Both ways.");
            Assert.That(still, "A minute.");
            Assert.That(blown);
            Assert.That(left, Is.Zero, "The rest went after a minute.");
        });
    }

    [Test]
    public async Task ASmokeBallBreaksAtTheUsersFeetForAnAction()
    {
        await Load();
        var smoke = false;
        var spent = 0;
        await Server.WaitPost(() =>
        {
            var hero = Hero(1);
            var ball = SEntMan.SpawnAttachedTo("CFSmokeBallLesser", _map.Local(1, 0));
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, ball, checkActionBlocker: false, animate: false);
            var pool = SEntMan.EnsureComponent<CFActionPoolComponent>(hero);
            var actions = SEntMan.System<CFActionPoolSystem>();
            var before = actions.ReadyCount(hero, pool);
            SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(hero, ball, checkCanUse: false, checkCanInteract: false);
            smoke = HasGas(1, "CFSmoke");
            spent = before - actions.ReadyCount(hero, pool);
        });

        Assert.Multiple(() =>
        {
            Assert.That(smoke);
            Assert.That(spent, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ColdHurtsAWetCreatureTwice()
    {
        await Load();
        var odd = 0;
        var least = int.MaxValue;
        await Server.WaitPost(() =>
        {
            var mapUid = SEntMan.GetComponent<TransformComponent>(_map.Grid).MapUid!.Value;
            var outdoors = SEntMan.EnsureComponent<CFOutdoorsComponent>(mapUid);
            outdoors.Temperature = CFTemperatureBand.IncredibleCold;
            // Bare earth, open to the sky.
            var earth = Server.ResolveDependency<ITileDefinitionManager>()["CFFloorDirtSeedbed"];
            SEntMan.System<SharedMapSystem>().SetTile(Grid.Owner, Grid.Comp, Tile(1), new Tile(earth.TileId));
            var hero = Hero(1);
            Wet.Soak(hero);
            for (var i = 0; i < 8; i++)
            {
                var before = Lost(hero);
                SEntMan.System<CFOutdoorsWorldSystem>().Expose((mapUid, outdoors));
                var taken = Lost(hero) - before;
                odd += taken % 2;
                least = Math.Min(least, taken);
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(odd, Is.Zero, "4d6, twice.");
            Assert.That(least, Is.GreaterThanOrEqualTo(8));
            Assert.That(CFEnvironmentRules.Soaked(5, "Cold", false), Is.EqualTo(5));
            Assert.That(CFEnvironmentRules.Soaked(5, "Fire", true), Is.EqualTo(5), "Heat does not care.");
        });
    }

    [Test]
    public async Task ABurningFireDriesAndAColdOneDoesNot()
    {
        await Load();
        EntityUid hero = default;
        EntityUid fire = default;
        await Server.WaitPost(() =>
        {
            fire = SEntMan.SpawnAttachedTo("CFBonfire", _map.Local(1, 0));
            hero = Hero(2);
            Wet.Soak(hero);
        });

        await RunSeconds(8f);
        var unlit = false;
        await Server.WaitPost(() =>
        {
            unlit = IsWet(hero);
            var flammable = SEntMan.System<ServerFlammableSystem>();
            flammable.AdjustFireStacks(fire, 5f, ignite: true);
        });

        await RunSeconds(8f);
        var lit = true;
        await Server.WaitPost(() => lit = IsWet(hero));
        Assert.Multiple(() =>
        {
            Assert.That(unlit, "Still wet beside a dead fire.");
            Assert.That(lit, Is.False);
        });
    }

    [Test]
    public async Task PrestidigitationDries()
    {
        await Load();
        var dried = false;
        var wet = true;
        await Server.WaitPost(() =>
        {
            var hero = Hero(1);
            Wet.Soak(hero);
            dried = SEntMan.System<CFPrestidigitationSystem>().TryTrick(hero, hero, (byte) CFPrestidigitationTrick.Tidy);
            wet = IsWet(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(dried);
            Assert.That(wet, Is.False);
        });
    }
}
