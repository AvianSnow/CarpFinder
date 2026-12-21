using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Effects;

/// <summary>
/// The spells added for the iconic premade heroes on 10 December 2026: Caustic Blast, Divine Lance, Gouging Claw,
/// Haunting Hymn, Spout, Rousing Splash, Infectious Enthusiasm, Dizzying Colors, Grim Tendrils, Runic Body, Ill Omen
/// and Protector Tree. Saves are pinned with a fixed DC. A critical failure is checked on several creatures at once,
/// because a natural 20 lifts one of them to a plain failure.
/// </summary>
[TestFixture]
[TestOf(typeof(CFEffectSystem))]
public sealed class CFIconicSpellTest : GameTest
{
    private const int StartHp = 200;

    /// <summary>Every save is a critical failure, but a natural 20 lifts it to a failure.</summary>
    private const int AlwaysFailDc = 80;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFIconicSpellTestMob
  name: iconic spell test mob
  components:
  - type: MobState
  - type: MobThresholds
    thresholds:
      0: Alive
      1000: Dead
  - type: Damageable
    damageContainer: Biological
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore

- type: entity
  parent: CFIconicSpellTestMob
  id: CFIconicSpellTestMobNoArmor
  components:
  - type: CFCombatant
    level: 1
    armorClass: -40
    maxHp: 200
    currentHp: 200
";

    private CFDevMap _map = default!;

    private async Task Floor(Box2i footprint)
    {
        _map = await CFDevMap.Load(Pair, footprint, avoidStructures: true);
    }

    private EntityUid Mob(int x, int y, string prototype = "CFIconicSpellTestMob")
    {
        return SEntMan.SpawnAttachedTo(prototype, _map.Local(x, y));
    }

    private int Hp(EntityUid uid)
    {
        return SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp;
    }

    private EntityUid Spell(string prototype, int? fixedDc = null, byte mode = 0)
    {
        var action = SEntMan.Spawn(prototype, MapCoordinates.Nullspace);
        if (fixedDc is { } dc)
        {
            var check = SEntMan.GetComponent<CFCheckComponent>(action);
            check.DcSource = CFDcSource.Fixed;
            check.FixedDc = dc;
        }

        if (mode != 0)
            SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = mode;

        return action;
    }

    private MapCoordinates At(int x, int y)
    {
        return SEntMan.System<SharedTransformSystem>().ToMapCoordinates(_map.Local(x, y));
    }

    private int Persistent(EntityUid uid, string type)
    {
        if (!SEntMan.TryGetComponent(uid, out CFPersistentDamageComponent persistent))
            return 0;

        return persistent.Entries.Where(e => e.DamageType.Id == type).Sum(e => e.Flat);
    }

    /// <summary>Caustic Blast: a 5-foot burst at a point; a critical failure adds persistent acid.</summary>
    [Test]
    public async Task CausticBlastBurstsAndBurnsOnACriticalFailure()
    {
        await Floor(new Box2i(-1, -1, 5, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var targets = new[] { Mob(4, -1), Mob(4, 0), Mob(4, 1) };
            var outside = Mob(1, 1);

            var count = SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFCausticBlast", AlwaysFailDc), caster, At(4, 0));

            Assert.That(count, Is.EqualTo(3));
            Assert.That(targets.All(t => Hp(t) < StartHp), "Each creature in the burst takes acid damage.");
            Assert.That(targets.Any(t => Persistent(t, "Acid") > 0), "A critical failure adds persistent acid.");
            Assert.That(Hp(outside), Is.EqualTo(StartHp));
            Assert.That(Hp(caster), Is.EqualTo(StartHp));
        });
    }

    /// <summary>Divine Lance: a spell attack for spirit damage.</summary>
    [Test]
    public async Task DivineLanceDealsSpiritDamage()
    {
        await Floor(new Box2i(-1, -1, 4, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var target = Mob(3, 0, "CFIconicSpellTestMobNoArmor");

            SEntMan.System<CFEffectSystem>().ResolveTarget(Spell("CFDivineLance"), caster, target);

            Assert.That(Hp(target), Is.InRange(StartHp - 16, StartHp - 2), "2d4 spirit, doubled on a critical hit.");
        });
    }

    /// <summary>Gouging Claw: the chosen damage type, and persistent bleed with it.</summary>
    [Test]
    public async Task GougingClawBleeds()
    {
        await Floor(new Box2i(-1, -1, 2, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var target = Mob(1, 0, "CFIconicSpellTestMobNoArmor");

            SEntMan.System<CFEffectSystem>().ResolveTarget(Spell("CFGougingClaw", mode: 2), caster, target);

            Assert.That(Hp(target), Is.LessThan(StartHp));
            Assert.That(Persistent(target, "Bleed"), Is.InRange(2, 4), "2 persistent bleed, 4 on a critical hit.");
        });
    }

    /// <summary>Haunting Hymn: a cone of sonic damage, and deafened on a critical failure.</summary>
    [Test]
    public async Task HauntingHymnDeafensOnACriticalFailure()
    {
        // The footprint's top is exclusive. Keep all three targets, including (2, 1), clear of walls.
        await Floor(new Box2i(-1, -1, 4, 2));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var targets = new[] { Mob(2, -1), Mob(2, 0), Mob(2, 1) };
            var behind = Mob(-1, 0);

            SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFHauntingHymn", AlwaysFailDc), caster, At(3, 0));

            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(targets.All(t => Hp(t) < StartHp));
            Assert.That(targets.Any(t => conditions.Value(t, CFConditionKind.Deafened) > 0 || conditions.Has(t, CFConditionKind.Deafened)));
            Assert.That(Hp(behind), Is.EqualTo(StartHp));
        });
    }

    /// <summary>Spout: one 5-foot square of bludgeoning water, and off-guard on a critical failure.</summary>
    [Test]
    public async Task SpoutHitsOneSquare()
    {
        await Floor(new Box2i(-1, -1, 5, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var target = Mob(4, 0);
            var beside = Mob(3, 0);

            var count = SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFSpout", AlwaysFailDc), caster, At(4, 0));

            Assert.That(count, Is.EqualTo(1));
            Assert.That(Hp(target), Is.LessThan(StartHp));
            Assert.That(Hp(beside), Is.EqualTo(StartHp));
        });
    }

    /// <summary>Rousing Splash: temporary Hit Points on an ally.</summary>
    [Test]
    public async Task RousingSplashGivesTemporaryHitPoints()
    {
        await Floor(new Box2i(-1, -1, 3, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var ally = Mob(2, 0);
            var party = SEntMan.System<CFPartySystem>();
            party.Join(caster, "IconicTest");
            party.Join(ally, "IconicTest");

            SEntMan.System<CFEffectSystem>().ResolveTarget(Spell("CFRousingSplash"), caster, ally);

            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(ally).TemporaryHp, Is.InRange(1, 4));
        });
    }

    /// <summary>Infectious Enthusiasm: the chosen bonus for the caster and allies in reach, not for others.</summary>
    [Test]
    public async Task InfectiousEnthusiasmSharesTheChosenBonus()
    {
        await Floor(new Box2i(-1, -1, 4, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var ally = Mob(2, 0);
            var stranger = Mob(3, 0);
            var party = SEntMan.System<CFPartySystem>();
            party.Join(caster, "IconicTest");
            party.Join(ally, "IconicTest");

            SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFInfectiousEnthusiasm", mode: 2), caster, At(1, 0));

            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(caster, CFBonusStat.Will), Is.EqualTo(1));
            Assert.That(bonuses.Total(ally, CFBonusStat.Will), Is.EqualTo(1));
            Assert.That(bonuses.Total(ally, CFBonusStat.AttackRoll), Is.EqualTo(0), "Only the chosen mode's bonus.");
            Assert.That(bonuses.Total(stranger, CFBonusStat.Will), Is.EqualTo(0));
        });
    }

    /// <summary>Dizzying Colors: a critical failure blinds.</summary>
    [Test]
    public async Task DizzyingColorsBlinds()
    {
        // The footprint's top is exclusive. Keep all three targets, including (2, 1), clear of walls.
        await Floor(new Box2i(-1, -1, 4, 2));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var targets = new[] { Mob(2, -1), Mob(2, 0), Mob(2, 1) };

            SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFDizzyingColors", AlwaysFailDc), caster, At(3, 0));

            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(targets.All(t => conditions.Has(t, CFConditionKind.Blinded)), "Failure and critical failure both blind.");
        });
    }

    /// <summary>Grim Tendrils: a line of void damage that leaves living creatures bleeding.</summary>
    [Test]
    public async Task GrimTendrilsBleedTheLiving()
    {
        await Floor(new Box2i(-1, -1, 6, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var near = Mob(2, 0);
            var far = Mob(5, 0);

            SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFGrimTendrils", AlwaysFailDc), caster, At(6, 0));

            Assert.That(Hp(near), Is.LessThan(StartHp));
            Assert.That(Hp(far), Is.LessThan(StartHp));
            Assert.That(Persistent(near, "Bleed"), Is.InRange(1, 2));
            Assert.That(Hp(caster), Is.EqualTo(StartHp));
        });
    }

    /// <summary>Runic Body: unarmed attacks count as +1 striking.</summary>
    [Test]
    public async Task RunicBodyMakesUnarmedAttacksStriking()
    {
        await Floor(new Box2i(-1, -1, 1, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);

            SEntMan.System<CFEffectSystem>().ResolveTarget(Spell("CFRunicBody"), caster, caster);

            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(caster, CFBonusStat.UnarmedPotency), Is.EqualTo(1));
            Assert.That(bonuses.Total(caster, CFBonusStat.UnarmedDice), Is.EqualTo(1));
        });
    }

    /// <summary>Ill Omen: misfortune on the next roll, or on every roll after a critical failure.</summary>
    [Test]
    public async Task IllOmenTakesTheLowerRoll()
    {
        await Floor(new Box2i(-1, -1, 3, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            var target = Mob(2, 0);
            var bonuses = SEntMan.System<CFBonusSystem>();

            SEntMan.System<CFEffectSystem>().ResolveTarget(Spell("CFIllOmen", AlwaysFailDc), caster, target);

            var random = Server.ResolveDependency<IRobustRandom>();
            var lowered = 0;
            for (var i = 0; i < 20; i++)
            {
                if (bonuses.RollWithFortune(target, random, 20, fortune: false) < 20)
                    lowered++;

                // A plain failure only spoils one roll: put it back, so the loop tests the lower of two each time.
                if (!SEntMan.GetComponent<CFBonusesComponent>(target).MisfortuneLasts)
                    bonuses.GrantMisfortune(target, 6, lasts: false);
            }

            Assert.That(lowered, Is.GreaterThan(0), "A natural 20 is rolled again and the lower kept.");
            bonuses.GrantMisfortune(target, 6, lasts: false);
            Assert.That(bonuses.RollWithFortune(target, random, 20, fortune: true), Is.EqualTo(20), "Fortune and misfortune cancel.");
        });
    }

    /// <summary>Protector Tree: a tree grows where the spell is aimed.</summary>
    [Test]
    public async Task ProtectorTreeGrowsATree()
    {
        await Floor(new Box2i(-1, -1, 3, 1));
        await Server.WaitAssertion(() =>
        {
            var caster = Mob(0, 0);
            SEntMan.System<CFEffectSystem>().ResolveArea(Spell("CFProtectorTree"), caster, At(2, 0));

            var transform = SEntMan.System<SharedTransformSystem>();
            var aim = At(2, 0);
            var trees = new System.Collections.Generic.List<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<CFMaterialComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "CFProtectorTreeGrown")
                    trees.Add(uid);
            }

            Assert.That(trees, Has.Count.EqualTo(1));
            Assert.That((transform.GetMapCoordinates(trees[0]).Position - aim.Position).Length(), Is.LessThan(0.5f));
        });
    }
}
