using System;
using System.Collections.Generic;
using Content.Shared.Actions;
using Content.Shared.CF.ZLevels.Flight;
using Robust.Shared.Timing;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels;
using Content.Shared.CF.ZLevels.Damage;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>The homebrew mothfolk ancestry: what it eats, its body's rules, its heritages and its feats.</summary>
[TestFixture]
[TestOf(typeof(CFAncestryPrototype))]
public sealed class CFMothfolkTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 4, 2);
    private static readonly ProtoId<CFAncestryPrototype> Mothfolk = "Mothfolk";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: CFMobMothfolk
  id: CFMothfolkTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool

- type: entity
  parent: MobHuman
  id: CFMothfolkTestHuman
";

    private CFDevMap _map = default!;

    private CFCharacterFeatureSystem Features => SEntMan.System<CFCharacterFeatureSystem>();

    private EntityUid Moth(int x = 0)
    {
        var hero = SEntMan.SpawnAttachedTo("CFMothfolkTestHero", _map.Local(x, 0));
        Features.Apply(hero, Server.ProtoMan.Index(Mothfolk).Grants, "ancestry:Mothfolk");
        return hero;
    }

    private void Give(EntityUid hero, string kind, string id)
    {
        var grants = kind == "heritage"
            ? Server.ProtoMan.Index<CFHeritagePrototype>(id).Grants
            : Server.ProtoMan.Index<CFFeatPrototype>(id).Grants;
        Features.Apply(hero, grants, $"{kind}:{id}");
    }

    private List<Entity<StomachComponent>> Stomachs(EntityUid body)
    {
        return SEntMan.System<BodySystem>()
            .EnumerateOrgans<StomachComponent>(body)
            .Select(organ => new Entity<StomachComponent>(organ.Owner, organ.Comp2))
            .ToList();
    }

    private bool CanEat(EntityUid body, string food)
    {
        var item = SEntMan.SpawnAttachedTo(food, _map.Local(0, 1));
        var stomachs = Stomachs(body);
        return SEntMan.System<IngestionSystem>().IsDigestibleBy(item, stomachs, out _);
    }

    [Test]
    public async Task AMothfolkEatsCottonAndNothingElse()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool mothCotton = false, mothRation = true, mothShoes = true, humanCotton = true, humanRation = false;
        await Server.WaitPost(() =>
        {
            var moth = Moth();
            var human = SEntMan.SpawnAttachedTo("CFMothfolkTestHuman", _map.Local(2, 0));
            mothCotton = CanEat(moth, "CFCotton");
            mothRation = CanEat(moth, "CFRation");
            mothShoes = CanEat(moth, "CFClothingCommonShoes");
            humanCotton = CanEat(human, "CFCotton");
            humanRation = CanEat(human, "CFRation");
        });

        Assert.Multiple(() =>
        {
            Assert.That(mothCotton, "A mothfolk eats cotton.");
            Assert.That(mothRation, Is.False, "A ration is no food to a mothfolk.");
            Assert.That(mothShoes, Is.False, "Stock moths eat cloth; a mothfolk does not.");
            Assert.That(humanCotton, Is.False, "Nobody else can eat cotton.");
            Assert.That(humanRation, "A human still eats rations.");
        });
    }

    [Test]
    public async Task ChitinousNibblerAlsoTakesRationsAndShoes()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool cotton = false, ration = false, shoes = false;
        var stomachs = 0;
        await Server.WaitPost(() =>
        {
            var moth = Moth();
            Give(moth, "feat", "CFChitinousNibbler");
            Give(moth, "feat", "CFChitinousNibbler");
            stomachs = Stomachs(moth).Count;
            cotton = CanEat(moth, "CFCotton");
            ration = CanEat(moth, "CFRation");
            shoes = CanEat(moth, "CFClothingCommonShoes");
        });

        Assert.Multiple(() =>
        {
            Assert.That(stomachs, Is.EqualTo(1), "The stomach is swapped, not added to.");
            Assert.That(cotton);
            Assert.That(ration);
            Assert.That(shoes);
        });
    }

    [Test]
    public async Task NoFallHurtsAndCatFallDoesNotUndoIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool safe = false, stillSafe = false;
        var glide = 0;
        await Server.WaitPost(() =>
        {
            var falls = SEntMan.System<CFZLevelDamageSystem>();
            var moth = Moth();
            safe = falls.FallsSafely(moth);
            glide = SEntMan.GetComponent<CFSafeFallComponent>(moth).GlideFeet;
            Give(moth, "feat", "CFCatFall");
            stillSafe = falls.FallsSafely(moth);
        });

        Assert.Multiple(() =>
        {
            Assert.That(safe);
            Assert.That(glide, Is.EqualTo(5));
            Assert.That(stillSafe);
        });
    }

    [Test]
    public async Task PhototaxisIsAPenaltyAgainstLightAndVisualOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int plain = 0, light = 0, visual = 0, fire = 0;
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var moth = Moth();
            int Against(string trait) => conditions.DefenseModifier(moth, CFDefenseType.Will, new HashSet<ProtoId<CFTraitPrototype>> { trait });
            plain = conditions.DefenseModifier(moth, CFDefenseType.Will);
            light = Against("Light");
            visual = Against("Visual");
            fire = Against("Fire");
        });

        Assert.Multiple(() =>
        {
            Assert.That(light, Is.EqualTo(plain - 1));
            Assert.That(visual, Is.EqualTo(plain - 1));
            Assert.That(fire, Is.EqualTo(plain));
        });
    }

    [Test]
    public async Task HummingbirdTumblesBetterOnly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int tumble = 0, acrobatics = 0;
        await Server.WaitPost(() =>
        {
            var conditions = SEntMan.System<CFConditionSystem>();
            var moth = Moth();
            var before = conditions.SkillBonus(moth, "Acrobatics");
            Give(moth, "heritage", "HummingbirdMothfolk");
            tumble = conditions.SkillBonus(moth, "Acrobatics", CFBonusStat.TumbleThrough) - before;
            acrobatics = conditions.SkillBonus(moth, "Acrobatics") - before;
        });

        Assert.Multiple(() =>
        {
            Assert.That(tumble, Is.EqualTo(1));
            Assert.That(acrobatics, Is.Zero);
        });
    }

    [Test]
    public async Task AntennaeSenseFindsTheSquareOfAnUndetectedCreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFDetection before = default, near = default, far = default;
        await Server.WaitPost(() =>
        {
            var stealth = SEntMan.System<CFStealthSystem>();
            var moth = Moth();
            var close = SEntMan.SpawnAttachedTo("CFMothfolkTestHuman", _map.Local(2, 0));
            var away = SEntMan.SpawnAttachedTo("CFMothfolkTestHuman", _map.Local(4, 0));
            foreach (var hider in new[] { close, away })
            {
                var hiding = SEntMan.EnsureComponent<CFStealthComponent>(hider);
                hiding.Active = true;
                hiding.Detection[moth] = CFDetection.Undetected;
            }

            before = stealth.Detection(close, moth);
            new CFBriefSenseEffect { RangeFeet = 15 }.Apply(SEntMan, new CFEffectArgs { User = moth, Source = moth, Target = moth });
            near = stealth.Detection(close, moth);
            far = stealth.Detection(away, moth);
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(CFDetection.Undetected));
            Assert.That(near, Is.EqualTo(CFDetection.Hidden), "10 feet away is inside 15.");
            Assert.That(far, Is.EqualTo(CFDetection.Undetected), "20 feet away is outside it.");
        });
    }

    [Test]
    public async Task WingBeatGustPutsOutABurningCreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool burningBefore = false, burningAfter = true;
        await Server.WaitPost(() =>
        {
            var bonuses = SEntMan.System<CFBonusSystem>();
            var moth = Moth();
            var ally = SEntMan.SpawnAttachedTo("CFMothfolkTestHero", _map.Local(1, 0));
            bonuses.AddPersistent(ally, "Fire", 1, 6, 0, null);
            burningBefore = SEntMan.HasComponent<CFPersistentDamageComponent>(ally);
            new CFGustEffect().Apply(SEntMan, new CFEffectArgs { User = moth, Source = moth, Target = moth });
            burningAfter = SEntMan.TryGetComponent(ally, out CFPersistentDamageComponent fire)
                           && fire.Entries.Any(entry => entry.DamageType.Id == "Fire");
        });

        Assert.Multiple(() =>
        {
            Assert.That(burningBefore);
            Assert.That(burningAfter, Is.False);
        });
    }

    [Test]
    public async Task TrueFlightExpiresWithoutChangingFlutterGlide()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var moth = Moth();
            Give(moth, "feat", "CFTrueFlight");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(moth);
            var flight = SEntMan.System<CFCreatureFlightSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = actions.GetActions(moth).Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActTrueFlight");
            Assert.That(action.Comp.UseDelay, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(flight.CanFly(moth), Is.False);
            actions.PerformAction(moth, action, new CFActivityInstantEvent());
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(combat.TrueFlightUntil - now, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(flight.CanFly(moth));
            combat.TrueFlightUntil = now;
            Assert.That(flight.CanFly(moth), Is.False);
            Assert.That(SEntMan.System<CFZLevelDamageSystem>().FallsSafely(moth));
        });
    }

    [Test]
    public async Task TheAncestryHasItsHeritagesAndFeats()
    {
        await Server.WaitAssertion(() =>
        {
            var ancestry = Server.ProtoMan.Index(Mothfolk);
            var heritages = Server.ProtoMan.EnumeratePrototypes<CFHeritagePrototype>().Where(h => h.Ancestries.Any(a => a.Id == "Mothfolk")).ToList();
            var feats = Server.ProtoMan.EnumeratePrototypes<CFFeatPrototype>().Where(f => f.Ancestry?.Id == "Mothfolk").ToList();
            Assert.Multiple(() =>
            {
                Assert.That(ancestry.Species.Id, Is.EqualTo("CF-Mothfolk"));
                Assert.That(heritages, Has.Count.EqualTo(5));
                Assert.That(feats, Has.Count.EqualTo(8));
            });
        });
    }
}
