using System.Linq;
using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Lighting;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Influence;
using Content.Server.CF.GOAP.Steering;
using Content.Shared.CF.GOAP;
using Content.Shared.Light.Components;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Bright light, dim light and darkness, and what each does to eyes without the sense for it.</summary>
[TestFixture]
[TestOf(typeof(CFLightSystem))]
public sealed class CFLightTest : GameTest
{
    private const int Extreme = 60;

    private static readonly Box2i Footprint = new(-1, -1, 8, 2);

    // Dirty, because the test turns the light rules on and darkens the map.
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFLightTestLamp
  components:
  - type: PointLight
    radius: 4
    energy: 2

- type: entity
  parent: MobHuman
  id: CFLightTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFLightTestHero
  id: CFLightTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: [ CFLightTestFoe, CFGOAPBrain ]
  id: CFLightTestHunter

- type: entity
  parent: CFLightTestFoe
  id: CFLightTestFoeLowLight
  components:
  - type: CFSenses
    lowLightVision: true

- type: entity
  parent: CFLightTestFoe
  id: CFLightTestFoeDarkvision
  components:
  - type: CFSenses
    darkvision: true
";

    private CFDevMap _map = default!;

    private CFLightSystem Light => SEntMan.System<CFLightSystem>();

    private EntityUid Spawn(string id, int x, int y = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, y));
    }

    /// <summary>No sun, no ambient light and none of the arena's own lamps: only what the test lights.</summary>
    private void Darken()
    {
        Server.CfgMan.SetCVar(CFCVars.LightRules, true);
        var map = SEntMan.System<SharedMapSystem>().GetMap(_map.MapId);
        SEntMan.RemoveComponent<LightCycleComponent>(map);
        SEntMan.System<SharedMapSystem>().SetAmbientLight(_map.MapId, Color.Black);

        var lights = SEntMan.System<PointLightSystem>();
        var query = SEntMan.AllEntityQueryEnumerator<PointLightComponent>();
        while (query.MoveNext(out var uid, out var light))
        {
            lights.SetEnabled(uid, false, light);
        }

        Light.Forget();
    }

    [TestCase("BrightFetchling", 1, CFLightLevel.Dim)]
    [TestCase("AncientScaleAzarketi", 2, CFLightLevel.Dim)]
    [TestCase("LuminousSprite", 4, CFLightLevel.Bright)]
    public async Task NaturalGlowCanBeSuppressedAndRekindled(string heritage, int distance, CFLightLevel level)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            var hero = Spawn("CFLightTestHero", 0);
            var nearby = Spawn("CFLightTestFoe", distance);
            var pick = Server.ProtoMan.Index<CFHeritagePrototype>(heritage);
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, pick.Grants, heritage);
            var actions = SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .ToDictionary(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype!.ID, a => a.Owner);
            Assert.That(actions.ContainsKey("CFLight"), Is.EqualTo(heritage == "BrightFetchling"));
            Assert.That(actions.ContainsKey("CFShield"), Is.EqualTo(heritage == "BrightFetchling"));
            Assert.That(actions.ContainsKey("CFActChangeGlow"), Is.EqualTo(heritage == "LuminousSprite"));

            Assert.That(Light.LevelAt(nearby), Is.EqualTo(level));
            SEntMan.EventBus.RaiseLocalEvent(actions["CFActToggleGlow"], new CFActivityInstantEvent { Performer = hero });
            Assert.That(Light.LevelAt(nearby), Is.EqualTo(CFLightLevel.Darkness));
            SEntMan.EventBus.RaiseLocalEvent(actions["CFActToggleGlow"], new CFActivityInstantEvent { Performer = hero });
            Assert.That(Light.LevelAt(nearby), Is.EqualTo(level));

            if (heritage == "LuminousSprite")
            {
                var point = SEntMan.GetComponent<PointLightComponent>(hero);
                var color = point.Color;
                SEntMan.EventBus.RaiseLocalEvent(actions["CFActChangeGlow"], new CFActivityInstantEvent { Performer = hero });
                Assert.That(point.Color, Is.Not.EqualTo(color));
                Assert.That(Light.LevelAt(nearby), Is.EqualTo(level));
            }
        });
    }

    [Test]
    public async Task ALampIsBrightNearDimFartherAndAWallStopsIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            var near = Spawn("CFLightTestHero", 1);
            var mid = Spawn("CFLightTestHero", 3);
            var far = Spawn("CFLightTestHero", 6);
            Assert.That(Light.LevelAt(near), Is.EqualTo(CFLightLevel.Darkness), "Nothing is lit yet.");

            Spawn("CFLightTestLamp", 0);
            Light.Forget();
            Assert.Multiple(() =>
            {
                Assert.That(Light.LevelAt(near), Is.EqualTo(CFLightLevel.Bright));
                Assert.That(Light.LevelAt(mid), Is.EqualTo(CFLightLevel.Dim));
                Assert.That(Light.LevelAt(far), Is.EqualTo(CFLightLevel.Darkness));
            });

            SEntMan.SpawnAtPosition("WallSolid", _map.Local(2, 0));
            Light.Forget();
            Assert.That(Light.LevelAt(mid), Is.EqualTo(CFLightLevel.Darkness), "The wall stands between the lamp and the creature.");

            Server.CfgMan.SetCVar(CFCVars.LightRules, false);
            Assert.That(Light.LevelAt(far), Is.EqualTo(CFLightLevel.Bright), "With the rules off, everywhere is bright.");
        });
    }

    [TestCase(3, 5)]
    [TestCase(6, 11)]
    public async Task ShadowBlendingOnlyAnswersChecksThatItCanChange(int x, int dc)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            Spawn("CFLightTestLamp", 0);
            var hero = Spawn("CFLightTestHero", x);
            var plain = Spawn("CFLightTestFoe", 4, 1);
            var seer = Spawn("CFLightTestFoeDarkvision", 6, 1);
            var feat = Server.ProtoMan.Index(new Robust.Shared.Prototypes.ProtoId<CFFeatPrototype>("CFShadowBlending"));
            SEntMan.System<CFCharacterFeatureSystem>().Apply(hero, feat.Grants, "feat:CFShadowBlending");
            var conditions = SEntMan.System<CFConditionSystem>();
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(hero);
            Assert.That(conditions.TargetingDc(plain, hero), Is.EqualTo(dc));
            Assert.That(conditions.PassFlatCheck(plain, hero, d20: dc - 1), Is.False);
            Assert.That(conditions.PassFlatCheck(plain, hero, d20: dc + 2));
            conditions.ApplyConcealed(hero, 5, false, 6);
            Assert.That(conditions.PassFlatCheck(seer, hero, d20: 5));
            Assert.That(options.ReactionSpent, Is.Zero);

            Assert.That(conditions.PassFlatCheck(plain, hero, d20: dc + 1), Is.False);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
            Assert.That(conditions.PassFlatCheck(plain, hero, d20: dc));
        });
    }

    [Test]
    public async Task ShroudChangesOnlyItsObserversViewAndGreaterDarkvisionPiercesIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            Spawn("CFLightTestLamp", 0);
            var lit = Spawn("CFLightTestHero", 1);
            var actor = Spawn("CFLightTestFoeDarkvision", 4);
            var witness = Spawn("CFLightTestFoe", 5);
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.ApplyCondition(actor, CFConditionKind.Shrouded, 1, 60f, witness, 20));
            Assert.That(Light.PerceivedLight(lit, actor), Is.EqualTo(CFLightLevel.Dim));
            Assert.That(Light.PerceivedLight(lit, witness), Is.EqualTo(CFLightLevel.Bright));
            Assert.That(conditions.TargetingDc(actor, lit), Is.EqualTo(5));
            Assert.That(conditions.TargetingDc(witness, lit), Is.Zero);
            Assert.That(conditions.EndCondition(actor, CFConditionKind.Shrouded));
            Assert.That(Light.PerceivedLight(lit, actor), Is.EqualTo(CFLightLevel.Bright));

            var feat = Server.ProtoMan.Index(new Robust.Shared.Prototypes.ProtoId<CFFeatPrototype>("CFDefytheDarkness"));
            SEntMan.System<CFCharacterFeatureSystem>().Apply(actor, feat.Grants, "feat:CFDefytheDarkness");
            conditions.ApplyCondition(actor, CFConditionKind.Shrouded, 1, 60f, witness, 20);
            Assert.That(conditions.TargetingDc(actor, lit), Is.Zero);
            var spell = Spawn("CFShroudOfNight", 0);
            var attempt = new ActionAttemptEvent(actor, lit);
            SEntMan.EventBus.RaiseLocalEvent(spell, ref attempt);
            Assert.That(attempt.Cancelled);
        });
    }

    [Test]
    public async Task HuntersNeedLightOrAnotherSenseToFindTheirTarget()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            var uid = Spawn("CFLightTestHunter", 0);
            var hunter = SEntMan.GetComponent<CFGOAPComponent>(uid);
            var hero = Spawn("CFLightTestHero", 4);
            var goap = SEntMan.System<CFGOAPSystem>();
            goap.Start((uid, hunter));
            var senses = SEntMan.System<CFGOAPInfluenceMapSystem>();
            var square = SEntMan.GetComponent<TransformComponent>(hero).Coordinates;
            float LightAtHero() => senses.CellAt(_map.Grid, CFGOAPInfluenceLayer.Light, square).Intensity;

            SEntMan.EnsureComponent<CFGOAPSteeringComponent>(uid).Felt = hero;
            goap.Think((uid, hunter));
            Assert.That(hunter.Target, Is.Null);
            Assert.That(LightAtHero(), Is.Zero);

            var lamp = Spawn("CFLightTestLamp", 1);
            Light.Forget();
            Assert.That(LightAtHero(), Is.EqualTo(0.5f));
            goap.Think((uid, hunter));
            Assert.That(hunter.Target, Is.EqualTo(hero));
            Assert.That(CFGOAPSystem.Knows(hunter, CFGOAPFact.TargetVisible));

            SEntMan.System<PointLightSystem>().SetEnabled(lamp, false);
            Light.Forget();
            goap.Think((uid, hunter));
            Assert.That(LightAtHero(), Is.Zero);
            Assert.That(CFGOAPSystem.Knows(hunter, CFGOAPFact.TargetVisible), Is.False);
            Assert.That(hunter.Lkp, Is.Not.Null);

            var features = SEntMan.System<CFCharacterFeatureSystem>();
            features.GrantSense(uid, CFSense.LowLightVision);
            Assert.That(senses.CanLocate(uid, hero), Is.False);
            features.GrantSense(uid, CFSense.Scent, 30);
            Assert.That(senses.CanLocate(uid, hero));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.TargetingDc(uid, hero), Is.EqualTo(11));
            features.GrantSense(uid, CFSense.Darkvision);
            goap.Think((uid, hunter));
            Assert.That(CFGOAPSystem.Knows(hunter, CFGOAPFact.TargetVisible));
            Assert.That(conditions.TargetingDc(uid, hero), Is.Zero);
        });
    }

    [Test]
    public async Task DimLightConcealsAndDarknessHidesFromEyesWithoutTheSense()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            Spawn("CFLightTestLamp", 0);
            var lit = Spawn("CFLightTestHero", 1);
            var dim = Spawn("CFLightTestHero", 3);
            var dark = Spawn("CFLightTestHero", 6);
            var plain = Spawn("CFLightTestFoe", 4, 1);
            var lowLight = Spawn("CFLightTestFoeLowLight", 5, 1);
            var darkvision = Spawn("CFLightTestFoeDarkvision", 6, 1);
            Light.Forget();

            Assert.Multiple(() =>
            {
                Assert.That(Light.Obscured(lit, plain), Is.EqualTo(CFObscured.None));
                Assert.That(Light.Obscured(dim, plain), Is.EqualTo(CFObscured.Concealed));
                Assert.That(Light.Obscured(dark, plain), Is.EqualTo(CFObscured.Hidden));

                Assert.That(Light.Obscured(dim, lowLight), Is.EqualTo(CFObscured.None), "Low-light vision sees in dim light.");
                Assert.That(Light.Obscured(dark, lowLight), Is.EqualTo(CFObscured.Hidden));

                Assert.That(Light.Obscured(dim, darkvision), Is.EqualTo(CFObscured.None));
                Assert.That(Light.Obscured(dark, darkvision), Is.EqualTo(CFObscured.None), "Darkvision sees in darkness.");
            });

            Server.CfgMan.SetCVar(CFCVars.LightRules, false);
        });
    }

    [Test]
    public async Task ACreatureCanHideInTheDarkWithNoCover()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            Darken();
            var stealth = SEntMan.System<CFStealthSystem>();
            var hero = Spawn("CFLightTestHero", 0);
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Dexterity] = Extreme;
            var plain = Spawn("CFLightTestFoe", 3);

            Assert.That(stealth.CoverBonus(hero, plain), Is.Zero);
            Assert.That(stealth.TryHide(hero), "Darkness is enough to hide in from eyes that cannot see in it.");
            Assert.That(stealth.Detection(hero, plain), Is.EqualTo(CFDetection.Hidden));

            var seer = Spawn("CFLightTestHero", 0, 1);
            SEntMan.GetComponent<CFAbilityScoreComponent>(seer).AbilityModifiers[CFAbility.Dexterity] = Extreme;
            SEntMan.DeleteEntity(plain);
            Spawn("CFLightTestFoeDarkvision", 3, 1);
            Assert.That(stealth.TryHide(seer), Is.False, "Darkvision sees it standing in the open.");

            Server.CfgMan.SetCVar(CFCVars.LightRules, false);
        });
    }
}
