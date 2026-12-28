using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Surfaces;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Overlays;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Surfaces;

/// <summary>
/// One liquid each for spells, potions and bombs: every flask breaks and spills wherever it comes down, liquids wash
/// each other away, and whatever ends takes only its own liquid out of a tile's puddle.
/// </summary>
[TestFixture]
[TestOf(typeof(CFShatterSystem))]
[TestOf(typeof(CFSurfaceLiquidSystem))]
public sealed class CFSharedLiquidTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 6, 2);
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly ProtoId<ReagentPrototype> Grease = "CFGrease";
    private static readonly ProtoId<ReagentPrototype> Acid = "CFAcid";
    private static readonly ProtoId<ReagentPrototype> Draught = "CFHealingDraught";
    private static readonly ProtoId<ReagentPrototype> Lightning = "CFBottledLightning";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFLiquidTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 100
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFDevMap _map = default!;

    private CFSurfaceLiquidSystem Liquids => SEntMan.System<CFSurfaceLiquidSystem>();

    private int Hp(EntityUid uid) => SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;

    private EntityUid Spill(EntityCoordinates at, ProtoId<ReagentPrototype> reagent, int units)
    {
        SEntMan.System<SharedPuddleSystem>().TrySpillAt(at, new Solution(reagent, FixedPoint2.New(units)), out var puddle, sound: false);
        return puddle;
    }

    /// <summary>How much of a liquid lies on this test's map.</summary>
    private float Spilled(ProtoId<ReagentPrototype> reagent)
    {
        var total = 0f;
        var map = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(0, 0)).MapId;
        var query = SEntMan.AllEntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == map)
                total += Liquids.Amount(uid, reagent).Float();
        }

        return total;
    }

    /// <summary>A bomb that reaches nobody used to break and do nothing: no splash, nothing on the floor.</summary>
    [Test]
    public async Task ABombThatLandsOnTheFloorSplashesAndSpills()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid bystander = default;
        EntityUid bomb = default;
        var spilled = 0f;
        await Server.WaitPost(() =>
        {
            bystander = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(2, 0));
            bomb = SEntMan.SpawnAttachedTo("CFBottledLightningLesser", _map.Local(3, 0));
            SEntMan.System<CFShatterSystem>().Shatter((bomb, SEntMan.GetComponent<CFShatterComponent>(bomb)), null);
            spilled = Spilled(Lightning);
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(bomb), "It breaks.");
                Assert.That(Hp(bystander), Is.EqualTo(49), "1 splash damage, one tile away.");
                Assert.That(spilled, Is.EqualTo(15f).Within(0.01f), "And it spills what was in it.");
            });
        });
    }

    /// <summary>A real throw at bare floor gets there through LandEvent.</summary>
    [Test]
    public async Task AThrownBombBreaksOnBareFloor()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid bomb = default;
        await Server.WaitPost(() =>
        {
            var thrower = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(0, 0));
            bomb = SEntMan.SpawnAttachedTo("CFVersatileVialAcid", _map.Local(0, 0));
            SEntMan.System<ThrowingSystem>().TryThrow(bomb, new Vector2(4f, 0f), user: thrower);
        });

        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(bomb));
            Assert.That(Spilled(Acid), Is.GreaterThan(10f), "Acid dries slowly, so most is still there.");
        });
    }

    [Test]
    public async Task AnElixirThrownAtACreatureWorksAsIfDrunk()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid friend = default;
        var before = true;
        await Server.WaitPost(() =>
        {
            var thrower = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(0, 0));
            friend = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(3, 0));
            before = SEntMan.HasComponent<NightVisionComponent>(friend);
            var elixir = SEntMan.SpawnAttachedTo("CFDarkvisionElixirLesser", _map.Local(0, 0));
            SEntMan.System<SharedPhysicsSystem>().WakeBody(friend);
            SEntMan.System<ThrowingSystem>().TryThrow(elixir, new Vector2(5f, 0f), user: thrower);
        });

        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(friend), "Darkvision, as from a drink.");
        });
    }

    [Test]
    public async Task WaterWashesAcidAway()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var puddle = Spill(_map.Local(0, 0), Acid, 10);
            Spill(_map.Local(0, 0), Water, 4);
            Assert.That(Liquids.Amount(puddle, Acid).Float(), Is.EqualTo(6f).Within(0.01f), "A little water only thins it.");

            Spill(_map.Local(0, 0), Water, 10);
            Assert.That(Liquids.Amount(puddle, Acid).Float(), Is.Zero);
            Assert.That(Liquids.Amount(puddle, Water).Float(), Is.GreaterThan(0f));
        });
    }

    /// <summary>The end of a Grease spell used to delete the tile's whole puddle.</summary>
    [Test]
    public async Task GreaseLeavesTheBloodItLayIn()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid puddle = default;
        var greased = 0f;
        await Server.WaitPost(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(0, 0));
            puddle = Spill(_map.Local(2, 0), Blood, 10);
            var aim = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(2, 0));
            var fill = new CFFill { Reagent = Grease, UnitsPerTile = 15f, SpreadSeconds = 0f, LingerSeconds = 1f };
            SEntMan.System<CFAreaFillSystem>().Splash(caster, caster, aim, CFAreaShape.Square, 5, fill);
            greased = Liquids.Amount(puddle, Grease).Float();
        });

        await RunSeconds(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(greased, Is.EqualTo(15f).Within(0.01f));
            Assert.That(Liquids.Amount(puddle, Grease).Float(), Is.Zero, "The spell's grease goes.");
            Assert.That(Liquids.Amount(puddle, Blood).Float(), Is.GreaterThan(0f), "The blood stays.");
        });
    }

    [Test]
    public async Task AUsedHealingPuddleLeavesTheWaterItWasIn()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        EntityUid puddle = default;
        await Server.WaitPost(() =>
        {
            puddle = Spill(_map.Local(1, 0), Water, 20);
            var potion = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", _map.Local(1, 0));
            SEntMan.System<CFShatterSystem>().Shatter((potion, SEntMan.GetComponent<CFShatterComponent>(potion)), null);
            hero = SEntMan.SpawnAttachedTo("CFLiquidTestHero", _map.Local(1, 0));
            SEntMan.System<CFConditionSystem>().KnockProne(hero);
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hp(hero), Is.InRange(51, 58), "1d8 restored, once.");
            Assert.That(SEntMan.HasComponent<CFHealingPuddleComponent>(puddle), Is.False);
            Assert.That(Liquids.Amount(puddle, Draught).Float(), Is.Zero);
            Assert.That(Liquids.Amount(puddle, Water).Float(), Is.GreaterThan(0f));
        });
    }

    /// <summary>A new bomb or potion that spills nothing is a mistake.</summary>
    [Test]
    public async Task EveryBombAndPotionSpillsSomething()
    {
        await Server.WaitAssertion(() =>
        {
            var dry = new List<string>();
            foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || !proto.TryComp<CFBombComponent>(out _, SEntMan.ComponentFactory)
                    && !proto.TryComp<CFSmashPotionComponent>(out _, SEntMan.ComponentFactory))
                {
                    continue;
                }

                if (!proto.TryComp<CFShatterComponent>(out var shatter, SEntMan.ComponentFactory) || shatter.Reagent == null)
                    dry.Add(proto.ID);
            }

            Assert.That(dry, Is.Empty);
        });
    }
}
