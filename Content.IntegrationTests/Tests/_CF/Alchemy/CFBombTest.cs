using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Alchemy;

/// <summary>
/// The lesser bombs of Player Core 2 and our own flasks: what each does to whoever it hits, and what it leaves.
/// </summary>
[TestFixture]
[TestOf(typeof(CFBombSystem))]
public sealed class CFBombTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 6, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFBombTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 100
    printedFortitude: -60
    printedReflex: -60
    printedWill: -60
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFBombTestHero
  id: CFBombTestNimble
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 100
    printedFortitude: 60
    printedReflex: 60
    printedWill: 60
";

    private CFDevMap _map = default!;

    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private EntityUid Creature(int x, string id = "CFBombTestHero") => SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));

    private void Spill(int x, string reagent, int units)
    {
        SEntMan.System<SharedPuddleSystem>().TrySpillAt(_map.Local(x, 0), new Solution(reagent, FixedPoint2.New(units)), out _, sound: false);
    }

    private EntityUid? On<T>(int x) where T : IComponent
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(_map.Grid);
        var anchored = maps.GetAnchoredEntities(_map.Grid, grid, maps.TileIndicesFor(_map.Grid, grid, _map.Local(x, 0)));
        while (anchored.MoveNext(out var uid))
        {
            if (SEntMan.HasComponent<T>(uid.Value))
                return uid;
        }

        return null;
    }

    private float Amount(int x, string reagent)
    {
        return On<PuddleComponent>(x) is { } puddle ? SEntMan.System<CFSurfaceLiquidSystem>().Amount(puddle, reagent).Float() : 0f;
    }

    /// <summary>The bomb's Strike has resolved on the target: what the Strike itself deals is not in this.</summary>
    private void Strike(string bomb, EntityUid user, EntityUid target, CFDegree degree)
    {
        var uid = SEntMan.SpawnAttachedTo(bomb, _map.Local(0, 0));
        var ev = new CFStrikeResolvedEvent(user, target, degree, 1, false);
        SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    private int Speed(EntityUid uid) => SEntMan.System<CFBonusSystem>().Total(uid, CFBonusStat.Speed);

    private CFActivePersistentDamage Persistent(EntityUid uid) => SEntMan.GetComponent<CFPersistentDamageComponent>(uid).Entries.Single();

    private void Burn(int x)
    {
        SEntMan.System<CFSurfaceReactionSystem>().Touch(_map.Local(x, 0), "Fire", null);
    }

    private async Task Load()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
    }

    [Test]
    public async Task AnAcidFlaskEatsAwayAndLeavesAcid()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var target = Creature(1);
            var crit = Creature(4);
            Strike("CFAcidFlaskLesser", Creature(0), target, CFDegree.Success);
            Strike("CFAcidFlaskLesser", Creature(0), crit, CFDegree.CriticalSuccess);
            var entry = Persistent(target);
            Assert.Multiple(() =>
            {
                Assert.That((entry.DamageType.Id, entry.Dice, entry.Die), Is.EqualTo(("Acid", 1, 6)));
                Assert.That(Persistent(crit).Dice, Is.EqualTo(2), "A critical hit doubles persistent damage.");
                Assert.That(Hp(target), Is.EqualTo(99), "1 splash.");
                Assert.That(Amount(1, "CFAcid"), Is.EqualTo(15f).Within(0.1f));
            });
        });
    }

    [Test]
    public async Task AFrostVialSlowsAndFreezesTheWaterRoundIt()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var target = Creature(1);
            Spill(2, "Water", 30);
            Spill(4, "Water", 30);
            Strike("CFFrostVialLesser", Creature(0), target, CFDegree.Success);
            Assert.Multiple(() =>
            {
                Assert.That(Speed(target), Is.EqualTo(-5));
                Assert.That(Amount(2, "CFIce"), Is.GreaterThan(25f), "One tile over: the splash reaches it.");
                Assert.That(Amount(4, "CFIce"), Is.Zero);
            });
        });
    }

    [Test]
    public async Task ABlightBombPoisonsAndADreadAmpouleFrightens()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var user = Creature(0);
            var blighted = Creature(1);
            var scared = Creature(3);
            var terrified = Creature(4);
            Strike("CFBlightBombLesser", user, blighted, CFDegree.Success);
            Strike("CFDreadAmpouleLesser", user, scared, CFDegree.Success);
            Strike("CFDreadAmpouleLesser", user, terrified, CFDegree.CriticalSuccess);
            var entry = Persistent(blighted);
            Assert.Multiple(() =>
            {
                Assert.That((entry.DamageType.Id, entry.Dice, entry.Die), Is.EqualTo(("Poison", 1, 4)));
                Assert.That(Amount(1, "CFPoison"), Is.EqualTo(15f).Within(0.1f));
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(scared).Frightened, Is.EqualTo(1));
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(terrified).Frightened, Is.EqualTo(2));
            });
        });
    }

    [Test]
    public async Task AGlueBombSlowsHoldsOnACriticalHitAndIsScrapedOff()
    {
        await Load();
        EntityUid target = default;
        EntityUid stuck = default;
        await Server.WaitAssertion(() =>
        {
            var user = Creature(0);
            // Nimble, so that the pool the bomb leaves under them adds nothing of its own.
            target = Creature(1, "CFBombTestNimble");
            stuck = Creature(4, "CFBombTestNimble");
            Strike("CFGlueBombLesser", user, target, CFDegree.Success);
            Strike("CFGlueBombLesser", user, stuck, CFDegree.CriticalSuccess);
            Assert.Multiple(() =>
            {
                Assert.That(Hp(target), Is.EqualTo(100), "Glue does not hurt.");
                Assert.That(Speed(target), Is.EqualTo(-10));
                Assert.That(SEntMan.GetComponentOrNull<CFConditionComponent>(target)?.Grabbed, Is.Not.True);
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(stuck).Grabbed, "Held fast for a round.");
            });
        });

        await RunSeconds(6.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(stuck).Grabbed, Is.False);
            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, target, typeof(Verb))
                .Single(v => v.Text == Server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("cf-glue-scrape"));
            verb.Act.Invoke();
            Assert.That(Speed(target), Is.Zero);
        });
    }

    /// <summary>Through the real Strike: a splash weapon never adds Strength, and glue deals nothing at all.</summary>
    [Test]
    public async Task BombsDoNotAddStrength()
    {
        await Server.WaitAssertion(() =>
        {
            var weapons = SEntMan.System<CFWeaponSystem>();
            var strong = new CFAbilityScoreComponent();
            strong.AbilityModifiers[CFAbility.Strength] = 4;
            foreach (var id in new[] { "CFAlchemistsFireLesser", "CFGlueBombLesser" })
            {
                Assert.That(weapons.TryStats(SEntMan.Spawn(id), out var stats), id);
                Assert.That(CFMelee.DamageBonus(strong, stats with { Ranged = true, ThrownStrike = true }), Is.Zero, id);
            }

            weapons.TryStats(SEntMan.Spawn("CFGlueBombLesser"), out var glue);
            Assert.That(CFMelee.RollStrikeDamage(Server.ResolveDependency<Robust.Shared.Random.IRobustRandom>(), glue, 7, true, 3), Is.Zero);
        });
    }

    [Test]
    public async Task GlueOnTheFloorCatchesWhoeverStepsIn()
    {
        await Load();
        EntityUid clumsy = default;
        EntityUid nimble = default;
        EntityUid[] others = null;
        await Server.WaitPost(() =>
        {
            Spill(1, "CFGlue", 15);
            Spill(3, "CFGlue", 15);
            Spill(5, "CFGlue", 15);
            clumsy = Creature(5);
            others = new[] { Creature(1), Creature(1) };
            nimble = Creature(3, "CFBombTestNimble");
            // A creature with no player tries to Escape in the very tick it is caught.
            foreach (var creature in others.Append(clumsy))
            {
                SEntMan.EnsureComponent<CFConditionComponent>(creature).NextEscape = TimeSpan.MaxValue;
            }
        });

        // A natural 20 makes it a plain failure, so one of three is enough.
        var held = false;
        for (var i = 0; i < 15; i++)
        {
            await Server.WaitRunTicks(1);
            await Server.WaitPost(() => held |= others.Append(clumsy).Any(c => SEntMan.GetComponentOrNull<CFConditionComponent>(c)?.Grabbed == true));
        }

        // Asserted on this thread, so that a failure on a reused pair keeps its message.
        var slowed = 0;
        var spared = 0;
        var burns = false;
        await Server.WaitPost(() =>
        {
            slowed = Speed(clumsy);
            spared = Speed(nimble);
            Burn(3);
            burns = On<CFSurfaceFireComponent>(3) != null;
        });

        Assert.Multiple(() =>
        {
            Assert.That(slowed, Is.EqualTo(-10));
            Assert.That(held, "A critical failure holds it.");
            Assert.That(spared, Is.Zero);
            Assert.That(burns, "Glue burns.");
        });
    }

    [Test]
    public async Task BrineStingsSlowsAndBurns()
    {
        await Load();
        EntityUid clumsy = default;
        await Server.WaitPost(() =>
        {
            Spill(1, "CFCausticBrine", 15);
            clumsy = Creature(1);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Hp(clumsy), Is.InRange(96, 99), "1d2, doubled.");
                Assert.That(Speed(clumsy), Is.EqualTo(-5));
            });

            Burn(1);
            Assert.That(On<CFSurfaceFireComponent>(1), Is.Not.Null);
        });
    }

    /// <summary>Sludge goes off in fire, which sets off the next pool. Poison flashes, but does not spread the fire.</summary>
    [Test]
    public async Task SludgeBlowsUpAndSetsOffTheNextPool()
    {
        await Load();
        EntityUid beside = default;
        EntityUid far = default;
        await Server.WaitPost(() =>
        {
            Spill(0, "CFSludge", 15);
            Spill(2, "CFSludge", 15);
            beside = Creature(1);
            far = Creature(5, "CFBombTestNimble");
            Burn(0);
        });

        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Amount(0, "CFSludge"), Is.Zero);
                Assert.That(Amount(2, "CFSludge"), Is.Zero, "The first blast reached it.");
                Assert.That(On<CFSurfaceFireComponent>(2), Is.Not.Null, "And left it burning.");
                Assert.That(Hp(beside), Is.LessThan(98), "Caught in it.");
                Assert.That(Hp(far), Is.EqualTo(100));
            });
        });
    }

    /// <summary>A wall across the arena strip stops the blast, for creatures and for the next pool alike.</summary>
    [Test]
    public async Task AWallStopsTheBlast()
    {
        await Load();
        EntityUid behind = default;
        await Server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
            {
                SEntMan.SpawnAttachedTo("CFWallStone", _map.Local(1, y));
            }

            Spill(0, "CFSludge", 15);
            Spill(2, "CFSludge", 15);
            behind = Creature(2);
        });

        await RunSeconds(0.2f);
        await Server.WaitPost(() => Burn(0));
        await RunSeconds(1f);
        var sludge = 0f;
        var hp = 0;
        await Server.WaitPost(() =>
        {
            sludge = Amount(2, "CFSludge");
            hp = Hp(behind);
        });

        Assert.Multiple(() =>
        {
            Assert.That(sludge, Is.GreaterThan(10f), "The fire does not go through a wall.");
            Assert.That(hp, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task PoisonFlashesInFire()
    {
        await Load();
        EntityUid beside = default;
        await Server.WaitPost(() =>
        {
            Spill(1, "CFPoison", 15);
            Spill(3, "CFPoison", 15);
            beside = Creature(0);
            Burn(1);
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Hp(beside), Is.LessThan(100));
                Assert.That(On<CFSurfaceFireComponent>(1), Is.Not.Null);
                Assert.That(Amount(3, "CFPoison"), Is.GreaterThan(10f), "Not lit by a poison flash.");
            });
        });
    }

    [TestCase("CFGreaseFlask", "CFGrease")]
    [TestCase("CFBrineFlask", "CFCausticBrine")]
    [TestCase("CFSludgeFlask", "CFSludge")]
    [TestCase("CFGlueBombLesser", "CFGlue")]
    public async Task AFlaskSpillsItsLiquid(string flask, string reagent)
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(flask, _map.Local(2, 0));
            SEntMan.System<CFShatterSystem>().Shatter((uid, SEntMan.GetComponent<CFShatterComponent>(uid)), null);
            Assert.That(Amount(2, reagent), Is.GreaterThanOrEqualTo(14.9f));
        });
    }
}
