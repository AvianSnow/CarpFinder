using Content.IntegrationTests.Tests.CF.Character;
using Content.Server.CF.Classes;
using Content.Shared.CF.Classes;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Robust.Shared.Prototypes;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Scent;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>A Summoner's eidolon: manifesting it, what it is, and the Hit Points the two share.</summary>
[TestFixture]
[TestOf(typeof(CFEidolonServerSystem))]
public sealed class CFEidolonTest : GameTest
{
    private static readonly ProtoId<CFFeatPrototype> ExpandedSensesId = "CFExpandedSenses";
    private static readonly ProtoId<CFFeatPrototype> SteedFormId = "CFSteedForm";
    private static readonly ProtoId<CFFeatPrototype> HulkingSizeId = "CFHulkingSize";
    private static readonly ProtoId<CFFeatPrototype> ShrinkDownId = "CFShrinkDown";
    private static readonly ProtoId<CFFeatPrototype> GliderFormId = "CFGliderForm";

    private static readonly Box2i Footprint = new(-2, -2, 4, 3);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFEidolonHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 40
    currentHp: 40
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
  - type: CFExperience

- type: entity
  parent: CFEidolonHero
  id: CFEidolonFoe
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
    armorClass: 1
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private CFDevMap _map = default!;

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();

    private CFEidolonServerSystem Eidolons => SEntMan.System<CFEidolonServerSystem>();

    private EntityUid Spawn(string id, int x = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));

    private EntityUid Summoner(params string[] choices)
    {
        var hero = Spawn("CFEidolonHero");
        foreach (var feature in Server.ProtoMan.Index(new ProtoId<CFClassPrototype>("Summoner")).Features.Where(f => f.Level == 1))
        {
            Features.Apply(hero, feature.Grants, feature.Name);
        }

        foreach (var id in choices)
        {
            Features.Apply(hero, Server.ProtoMan.Index<CFClassChoicePrototype>(id).Grants, id);
        }

        return hero;
    }

    private EntityUid Action(EntityUid hero, string id)
    {
        foreach (var action in SEntMan.System<SharedActionsSystem>().GetActions(hero))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == id)
                return action;
        }

        Assert.Fail($"{id} was not granted");
        return default;
    }

    private CFEidolonLinkComponent Link(EntityUid hero) => SEntMan.GetComponent<CFEidolonLinkComponent>(hero);

    private void Manifest(EntityUid hero)
    {
        var ev = new CFActivityInstantEvent { Performer = hero };
        SEntMan.EventBus.RaiseLocalEvent(Action(hero, "CFActManifestEidolon"), ev);
    }

    private CFCombatantComponent Combat(EntityUid mob) => SEntMan.GetComponent<CFCombatantComponent>(mob);

    [TestCase("EidolonBeast", false, false)]
    [TestCase("EidolonFey", false, false)]
    [TestCase("EidolonDragon", true, false)]
    [TestCase("EidolonDevotionPhantom", true, false)]
    [TestCase("EidolonBeast", true, true)]
    [TestCase("EidolonOoze", true, true)]
    public async Task InnateSensesFollowTheChoice(string choice, bool dark, bool expanded)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner(choice, "EidolonKeyStrength", "EidolonAttackSlashing");
            if (expanded)
                Features.Apply(hero, Server.ProtoMan.Index(ExpandedSensesId).Grants, "feat:CFExpandedSenses");

            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            var senses = SEntMan.GetComponent<CFSensesComponent>(eidolon);
            Assert.That(senses.Sightless, Is.False);
            Assert.That(senses.Darkvision, Is.EqualTo(dark));
            Assert.That(senses.LowLightVision, Is.EqualTo(!dark || expanded));
            Assert.That(senses.ImpreciseFeet, Is.EqualTo(expanded ? 30 : 0));
            Assert.That(SEntMan.HasComponent<CFSmellerComponent>(eidolon), Is.EqualTo(expanded));
            Assert.That(SEntMan.HasComponent<CFSensesComponent>(hero), Is.False);
        });
    }

    [Test]
    public async Task InnateSensesEndAtSixtyFeetForAnOoze()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonOoze", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            var ooze = Link(hero).Eidolon;
            var light = SEntMan.System<CFLightSystem>();
            var conditions = SEntMan.System<CFConditionSystem>();
            var near = Spawn("CFEidolonFoe", 13);
            var far = Spawn("CFEidolonFoe", 14);
            Assert.That(light.PreciseSense(ooze, near));
            Assert.That(light.PreciseSense(ooze, far), Is.False);
            Assert.That(conditions.TargetingDc(ooze, near), Is.Zero);
            Assert.That(conditions.TargetingDc(ooze, far), Is.EqualTo(11));
            Assert.That(conditions.IsImmuneToTraits(ooze, ["Visual"]));
            Assert.That(conditions.IsImmuneToTraits(ooze, ["Auditory"]), Is.False);
        });
    }

    [Test]
    public async Task ManifestBringsItAndSendsItBack()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, eidolon = default;
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            eidolon = Link(hero).Eidolon;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(eidolon), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(eidolon).EntityName, Is.EqualTo("beast eidolon"));
            Manifest(hero);
            Assert.That(Link(hero).Eidolon.IsValid(), Is.False);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(eidolon), Is.True));
    }

    [TestCase("EidolonKeyStrength", 17, false)]
    [TestCase("EidolonKeyDexterity", 18, true)]
    public async Task ItsStatisticsFollowTheBuild(string key, int armor, bool finesse)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", key, "EidolonAttackPiercing");
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            Assert.That(Combat(eidolon).ArmorClass, Is.EqualTo(armor));

            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(eidolon);
            Assert.That(options.NaturalType, Is.EqualTo("piercing"));
            Assert.That(options.NaturalFinesse, Is.EqualTo(finesse));
            Assert.That(Combat(eidolon).MaxHp, Is.EqualTo(40));
        });
    }

    [Test]
    public async Task AGhostCanTakeIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonPlant", "EidolonKeyStrength", "EidolonAttackBludgeoning");
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            Assert.That(SEntMan.HasComponent<GhostRoleComponent>(eidolon), Is.True);
            Assert.That(SEntMan.HasComponent<GhostTakeoverAvailableComponent>(eidolon), Is.True);
            Assert.That(SEntMan.HasComponent<Content.Shared.Weapons.Melee.MeleeWeaponComponent>(eidolon), Is.True, "a player in the body has to be able to swing");
            Assert.That(SEntMan.HasComponent<Content.Shared.Movement.Components.InputMoverComponent>(eidolon), Is.True);
        });
    }

    [Test]
    public async Task DamageToEitherBodyComesOutOfOnePool()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, eidolon = default;
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            eidolon = Link(hero).Eidolon;
            Combat(eidolon).CurrentHp -= 5;
        });
        await Pair.RunTicksSync(2);
        await Server.WaitPost(() =>
        {
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(35));
            Assert.That(Combat(eidolon).CurrentHp, Is.EqualTo(35));
            Combat(hero).CurrentHp -= 10;
            Combat(eidolon).CurrentHp -= 1;
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(24));
            Assert.That(Combat(eidolon).CurrentHp, Is.EqualTo(24));
        });
    }

    [Test]
    public async Task HealingEitherBodyHealsBoth()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, eidolon = default;
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Combat(hero).CurrentHp = 20;
            Manifest(hero);
            eidolon = Link(hero).Eidolon;
            Combat(eidolon).CurrentHp += 8;
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(28));
        });
    }

    [Test]
    public async Task ABlowThatEmptiesThePoolKnocksTheSummonerOutAndEndsTheEidolon()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, eidolon = default;
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            eidolon = Link(hero).Eidolon;
            Combat(eidolon).CurrentHp = 0;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(0));
            Assert.That(Link(hero).Eidolon.IsValid(), Is.False);
            Assert.That(SEntMan.Deleted(eidolon), Is.True);
        });
    }

    [Test]
    public async Task ItCannotStrayPastTheTether()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            var link = Link(hero);
            var pos = SEntMan.System<SharedTransformSystem>().GetWorldPosition(hero);
            var xform = SEntMan.GetComponent<TransformComponent>(link.Eidolon);
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(link.Eidolon, pos + new System.Numerics.Vector2(40, 0));
            Assert.That(xform.MapID, Is.Not.EqualTo(MapId.Nullspace));
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Link(hero).Eidolon.IsValid(), Is.False));
    }

    [Test]
    public async Task BoostEidolonLandsOnTheEidolon()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            var effects = SEntMan.System<CFEffectSystem>();
            var bonuses = SEntMan.System<CFBonusSystem>();
            effects.ResolveTarget(Action(hero, "CFBoostEidolon"), hero, hero);
            Assert.That(bonuses.Total(Link(hero).Eidolon, CFBonusStat.Damage), Is.EqualTo(2));
            Assert.That(bonuses.Total(hero, CFBonusStat.Damage), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task AnEidolonStrikeNeedsItInReach()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonAngerPhantom", "EidolonKeyStrength", "EidolonAttackSlashing");
            var foe = SEntMan.SpawnAttachedTo("CFEidolonFoe", _map.Local(4, 2));
            var far = new CFActivityTargetEvent { Performer = hero, Target = foe };
            SEntMan.EventBus.RaiseLocalEvent(Action(hero, "CFActFuriousStrike"), far);
            Assert.That(far.Handled, Is.False, "not manifested");

            Manifest(hero);
            var away = new CFActivityTargetEvent { Performer = hero, Target = foe };
            SEntMan.EventBus.RaiseLocalEvent(Action(hero, "CFActFuriousStrike"), away);
            Assert.That(away.Handled, Is.False, "out of reach");

            var near = Spawn("CFEidolonFoe", 1);
            var hit = new CFActivityTargetEvent { Performer = hero, Target = near };
            SEntMan.EventBus.RaiseLocalEvent(Action(hero, "CFActFuriousStrike"), hit);
            Assert.That(hit.Handled, Is.True);
        });
    }

    [Test]
    public async Task DragonBreathComesFromTheEidolonAndLeavesItStanding()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, eidolon = default;
        var foes = new EntityUid[6];
        await Server.WaitPost(() =>
        {
            hero = Summoner("EidolonDragon", "EidolonKeyStrength", "EidolonAttackSlashing");
            Manifest(hero);
            eidolon = Link(hero).Eidolon;
            for (var i = 0; i < foes.Length; i++)
            {
                foes[i] = Spawn("CFEidolonFoe", 2);
            }

            SEntMan.System<CFEffectSystem>().ResolveTarget(Action(hero, "CFActDragonBreath"), hero, hero);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            // Any one of them can save, but not all six.
            Assert.That(foes.Sum(foe => 500 - Combat(foe).CurrentHp), Is.GreaterThan(0));
            Assert.That(SEntMan.Deleted(eidolon), Is.False);
            Assert.That(Link(hero).Eidolon, Is.EqualTo(eidolon));
            Assert.That(Combat(hero).CurrentHp, Is.EqualTo(40));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RidingAnEidolonAccountsForSteedFormAndUnmanifest(bool steed)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Combat(hero).Size = CFSize.Small;
            if (steed)
                Features.Apply(hero, Server.ProtoMan.Index(SteedFormId).Grants, "feat:CFSteedForm");

            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            var actions = SEntMan.GetComponent<CFActionPoolComponent>(hero);
            SEntMan.System<CFConditionSystem>().RefreshMaxActions(hero);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(hero, hero, eidolon));
            Assert.That(Link(hero).Riding);
            Assert.That(actions.MaxActions, Is.EqualTo(steed ? 3 : 2));
            actions.Stamina = 1f;
            Eidolons.Unmanifest(hero, Link(hero));
            Assert.That(SEntMan.GetComponent<BuckleComponent>(hero).Buckled, Is.False);
            Assert.That(Link(hero).Riding, Is.False);
            Assert.That(actions.MaxActions, Is.EqualTo(3));
            Assert.That(actions.Stamina, Is.EqualTo(1f), "Dismounting cannot refund actions.");
        });
    }

    [Test]
    public async Task HulkingSizeLetsAMediumSummonerRideUntilShrinkDown()
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Combat(hero).Level = 8;
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(hero, hero, eidolon, popup: false), Is.False);
            var feat = Server.ProtoMan.Index(HulkingSizeId);
            Assert.That(feat.FitsClass("Summoner", 8));
            Assert.That(feat.FitsClass("Summoner", 7), Is.False);
            Features.Apply(hero, feat.Grants, "feat:CFHulkingSize");
            Assert.That(Combat(eidolon).Size, Is.EqualTo(CFSize.Large));
            var foe = Spawn("CFEidolonFoe", 3);
            var sizes = SEntMan.System<CFSizeSystem>();
            Assert.That(sizes.InReach(eidolon, foe));
            Assert.That(buckle.TryBuckle(hero, hero, eidolon));
            var system = SEntMan.System<CFEidolonSystem>();
            Assert.That(system.ToggleShrink(hero));
            Assert.That(Link(hero).Riding, Is.False);
            Assert.That(Combat(eidolon).Size, Is.EqualTo(CFSize.Small));
            Assert.That(sizes.InReach(eidolon, foe), Is.False);
            Assert.That(system.ToggleShrink(hero));
            Assert.That(Combat(eidolon).Size, Is.EqualTo(CFSize.Large));
            Assert.That(sizes.InReach(eidolon, foe));
        });
    }

    [Test]
    public async Task ShrinkDownNeedsAManifestedBodyAndRestoresItsSize()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Features.Apply(hero, Server.ProtoMan.Index(ShrinkDownId).Grants, "feat:CFShrinkDown");
            var action = Action(hero, "CFActShrinkDown");
            bool Toggle()
            {
                var ev = new CFActivityInstantEvent { Performer = hero };
                SEntMan.EventBus.RaiseLocalEvent(action, ev);
                return ev.Handled;
            }

            Assert.That(Toggle(), Is.False);
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            Assert.That(Toggle());
            Assert.That(Combat(eidolon).Size, Is.EqualTo(CFSize.Small));
            var body = SEntMan.GetComponent<CFBodySizeComponent>(eidolon);
            Assert.That(body.Height, Is.LessThan(1f));
            Assert.That(Combat(hero).Size, Is.EqualTo(CFSize.Medium));
            Assert.That(Toggle());
            Assert.That(Combat(eidolon).Size, Is.EqualTo(CFSize.Medium));
            Assert.That(body.Height, Is.EqualTo(1f));
        });
    }

    [Test]
    public async Task GliderFormOnlyGlidesTheManifestedEidolon()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Features.Apply(hero, Server.ProtoMan.Index(GliderFormId).Grants, "feat:CFGliderForm");
            var action = Action(hero, "CFActGliderForm");
            var ev = new CFActivityInstantEvent { Performer = hero };
            SEntMan.EventBus.RaiseLocalEvent(action, ev);
            Assert.That(ev.Handled, Is.False);
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            SEntMan.EnsureComponent<CFZPhysicsComponent>(eidolon);
            ev = new CFActivityInstantEvent { Performer = hero };
            SEntMan.EventBus.RaiseLocalEvent(action, ev);
            Assert.That(ev.Handled);
            Assert.That(SEntMan.HasComponent<CFGlidingComponent>(hero), Is.False);
            Assert.That(SEntMan.GetComponent<CFGlidingComponent>(eidolon).Descent, Is.EqualTo(0.5f / 6f).Within(0.001f));
        });
    }

    [Test]
    public async Task AmphibiousFormCapsSwimmingAtTwentyFiveFeet()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            foreach (var id in new[] { "CFAlacritousAction", "CFAmphibiousForm" })
                Features.Apply(hero, Server.ProtoMan.Index<CFFeatPrototype>(id).Grants, id);
            Manifest(hero);
            var eidolon = Link(hero).Eidolon;
            var walker = SEntMan.GetComponent<CFTerrainWalkerComponent>(eidolon);
            Assert.That(Combat(eidolon).SpeedFeet, Is.EqualTo(35));
            Assert.That(walker.SwimFeet, Is.EqualTo(25));
            Assert.That(walker.WaterBreathing);
            walker.Water = CFWaterState.Submerged;
            var water = SEntMan.System<CFWaterSystem>();
            Assert.That(water.AttackPenalty(eidolon, hero, "Slashing", ranged: false, unarmed: true), Is.Zero);
            Assert.That(water.AttackPenalty(eidolon, hero, "Slashing", ranged: false), Is.EqualTo(-2));
        });
    }

    [Test]
    public async Task AlacritousActionSpeedsTheEidolon()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Summoner("EidolonBeast", "EidolonKeyStrength", "EidolonAttackSlashing");
            Features.Apply(hero, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFAlacritousAction")).Grants, "feat");
            Manifest(hero);
            Assert.That(Combat(Link(hero).Eidolon).SpeedFeet, Is.EqualTo(35));
        });
    }

    [Test]
    public async Task EveryEidolonOptionCanBeApplied()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var count = 0;
        await Server.WaitPost(() =>
        {
            foreach (var choice in Server.ProtoMan.EnumeratePrototypes<CFClassChoicePrototype>().Where(c => c.Class.Id == "Summoner"))
            {
                Features.Apply(Spawn("CFEidolonHero"), choice.Grants, choice.ID);
                count++;
            }
        });

        Assert.That(count, Is.EqualTo(20));
    }
}
