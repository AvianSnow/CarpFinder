using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>The Champion's aura, on the real feats.</summary>
[TestFixture]
[TestOf(typeof(CFAuraSystem))]
public sealed class CFAuraTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 8, 2);
    private const int FarAway = 7;
    private const int StartHp = 500;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFAuraHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFAuraHero
  id: CFAuraFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    private static readonly HashSet<ProtoId<CFTraitPrototype>> Disease = new() { "Disease" };
    private static readonly HashSet<ProtoId<CFTraitPrototype>> Fear = new() { "Fear" };

    private CFDevMap _map = default!;

    private CFBonusSystem Bonuses => SEntMan.System<CFBonusSystem>();

    private CFConditionSystem Conditions => SEntMan.System<CFConditionSystem>();

    private EntityUid Spawn(string id = "CFAuraHero", int x = 0)
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
    }

    private EntityUid Champion(params string[] feats)
    {
        var hero = Spawn();
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        var aura = Server.ProtoMan.Index(new ProtoId<CFClassPrototype>("Champion")).Features.First(f => f.Name == "Champion's Aura");
        features.Apply(hero, aura.Grants, "feature:aura");
        foreach (var id in feats)
        {
            features.Apply(hero, Server.ProtoMan.Index<CFFeatPrototype>(id).Grants, $"feat:{id}");
        }

        return hero;
    }

    private void Move(EntityUid mob, int x)
    {
        SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, _map.Local(x, 0));
    }

    [Test]
    public async Task ABonusLastsWhileInsideAndOnlyForAllies()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ally = default, foe = default, hero = default;
        int inside = 0, enemy = 0, own = 0, outside = 0;
        await Server.WaitPost(() =>
        {
            hero = Champion("CFDivineHealth");
            ally = Spawn(x: 1);
            foe = Spawn("CFAuraFoe", 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            inside = Bonuses.Total(ally, CFBonusStat.Saves, traits: Disease);
            enemy = Bonuses.Total(foe, CFBonusStat.Saves, traits: Disease);
            own = Bonuses.Total(hero, CFBonusStat.Saves, traits: Disease);
            Move(ally, FarAway);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() => outside = Bonuses.Total(ally, CFBonusStat.Saves, traits: Disease));

        Assert.Multiple(() =>
        {
            Assert.That(inside, Is.EqualTo(1));
            Assert.That(enemy, Is.EqualTo(0));
            Assert.That(own, Is.EqualTo(2), "The aura does not add to the champion's own bonus.");
            Assert.That(outside, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ABonusEndsWhenTheAuraIsRemoved()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ally = default, hero = default;
        int before = 0, after = 0;
        await Server.WaitPost(() =>
        {
            hero = Champion("CFDivineHealth");
            ally = Spawn(x: 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            before = Bonuses.Total(ally, CFBonusStat.Saves, traits: Disease);
            SEntMan.RemoveComponent<CFAuraComponent>(hero);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitPost(() => after = Bonuses.Total(ally, CFBonusStat.Saves, traits: Disease));

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(1));
            Assert.That(after, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task AuraOfCourageEasesAlliesAndLightensTheChampion()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ally = default;
        int champion = 0, eased = 0;
        await Server.WaitPost(() =>
        {
            var hero = Champion("CFAuraofCourage");
            Conditions.ApplyFrightened(hero, 2);
            champion = Conditions.Frightened(hero);
            ally = Spawn(x: 1);
            SEntMan.GetComponent<CFActionPoolComponent>(ally).MaxActions = 30;
            Conditions.ApplyFrightened(ally, 3);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() => eased = Conditions.Frightened(ally));

        Assert.Multiple(() =>
        {
            Assert.That(champion, Is.EqualTo(1));
            Assert.That(eased, Is.EqualTo(2), "The first check after the aura appears eases by 1.");
        });
    }

    [Test]
    public async Task AuraOfDespairHoldsFrightenedAtOne()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid foe = default, other = default;
        int inside = 0, outside = 0, penalty = 0;
        await Server.WaitPost(() =>
        {
            Champion("CFAuraofDespair");
            foe = Spawn("CFAuraFoe", 1);
            other = Spawn("CFAuraFoe", FarAway);
            Conditions.ApplyFrightened(foe, 1);
            Conditions.ApplyFrightened(other, 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            penalty = Bonuses.Total(foe, CFBonusStat.Saves, traits: Fear);
            SEntMan.EventBus.RaiseLocalEvent(foe, new CFTurnRefilledEvent());
            SEntMan.EventBus.RaiseLocalEvent(other, new CFTurnRefilledEvent());
            inside = Conditions.Frightened(foe);
            outside = Conditions.Frightened(other);
        });

        Assert.Multiple(() =>
        {
            Assert.That(penalty, Is.EqualTo(-1));
            Assert.That(inside, Is.EqualTo(1));
            Assert.That(outside, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ShieldsOfTheSpiritProtectAlliesWhileTheShieldIsUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, ally = default, foe = default;
        var raisedWithoutShield = true;
        int armor = 0, hurt = 0, afterLowered = 0;
        await Server.WaitPost(() =>
        {
            hero = Champion();
            SEntMan.System<CFCharacterFeatureSystem>().Apply(
                hero,
                Server.ProtoMan.Index(new ProtoId<CFClassChoicePrototype>("DevotionShieldsOfTheSpirit")).Grants,
                "choice:shields");
            ally = Spawn(x: 1);
            foe = Spawn("CFAuraFoe", 2);

            var auras = SEntMan.System<CFAuraSystem>();
            raisedWithoutShield = auras.RaiseSpiritShields(hero);
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, Spawn("CFSteelShield"));
            var actions = SEntMan.System<SharedActionsSystem>();
            var cast = actions.GetActions(hero)
                .First(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "CFShieldsOfTheSpirit");
            actions.PerformAction(hero, cast, new CFSpellCastInstantEvent());
            armor = Bonuses.Total(ally, CFBonusStat.ArmorClass);

            auras.NoteAttacked(ally, foe);
            hurt = StartHp - SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp;

            var shields = SEntMan.System<CFShieldSystem>();
            shields.TryGetRaisedShield(hero, out var shield);
            shields.SetRaised(shield, false);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() => afterLowered = Bonuses.Total(ally, CFBonusStat.ArmorClass));

        Assert.Multiple(() =>
        {
            Assert.That(raisedWithoutShield, Is.False);
            Assert.That(armor, Is.EqualTo(1));
            Assert.That(hurt, Is.InRange(1, 4));
            Assert.That(afterLowered, Is.EqualTo(0));
        });
    }

    private CFAuraSystem Auras => SEntMan.System<CFAuraSystem>();

    private static CFAuraEffect Bonus(CFAuraAffects affects, int feet, CFBonusStat stat, int value)
    {
        return new CFAuraEffect { Affects = affects, SizeFeet = feet, Stat = stat, Type = CFBonusType.Status, Value = value };
    }

    private int Hurt(EntityUid mob)
    {
        return StartHp - SEntMan.GetComponent<CFCombatantComponent>(mob).CurrentHp;
    }

    [Test]
    public async Task TakingOneSourceAwayLeavesTheOthers()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid ally = default, hero = default;
        int armorBefore = 0, attackBefore = 0, armorAfter = 0, attackAfter = 0, left = 0;
        bool removed = false, wrongSource = true;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            ally = Spawn(x: 1);
            Auras.Add(hero, new[] { Bonus(CFAuraAffects.Allies, 15, CFBonusStat.ArmorClass, 1) }, source: "test:shield");
            Auras.Add(hero, new[] { Bonus(CFAuraAffects.Allies, 15, CFBonusStat.AttackRoll, 1) }, source: "test:shieldwall");
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            armorBefore = Bonuses.Total(ally, CFBonusStat.ArmorClass);
            attackBefore = Bonuses.Total(ally, CFBonusStat.AttackRoll);

            // Nothing was added by "test", and "test:shield" is not the start of another source's name.
            wrongSource = Auras.Remove(hero, "test");
            removed = Auras.Remove(hero, "test:shield");
            armorAfter = Bonuses.Total(ally, CFBonusStat.ArmorClass);
            attackAfter = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            left = Auras.Entries(SEntMan.GetComponent<CFAuraComponent>(hero)).Count;
        });

        Assert.Multiple(() =>
        {
            Assert.That(armorBefore, Is.EqualTo(1));
            Assert.That(attackBefore, Is.EqualTo(1));
            Assert.That(wrongSource, Is.False);
            Assert.That(removed, Is.True);
            Assert.That(armorAfter, Is.EqualTo(0), "Its bonus ends at once, not at the next check.");
            Assert.That(attackAfter, Is.EqualTo(1));
            Assert.That(left, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EachEffectReachesItsOwnDistanceAndSide()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, near = default, far = default, foeNear = default, foeFar = default;
        int nearArmor = 0, nearAttack = 0, farArmor = 0, farAttack = 0, foeNearSaves = 0, foeFarSaves = 0, foeAttack = 0;
        List<int> allyRings = null, enemyRings = null;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            near = Spawn(x: 1);
            far = Spawn(x: 5);
            foeNear = Spawn("CFAuraFoe", 2);
            foeFar = Spawn("CFAuraFoe", 6);

            // Mixed on purpose: near, far, near again, and both sides at one size.
            Auras.Add(hero, new[] { Bonus(CFAuraAffects.Allies, 15, CFBonusStat.ArmorClass, 1) }, source: "test:near");
            Auras.Add(hero, new[] { Bonus(CFAuraAffects.Allies, 60, CFBonusStat.AttackRoll, 1) }, source: "test:far");
            Auras.Add(hero, new[] { Bonus(CFAuraAffects.Enemies, 15, CFBonusStat.Saves, -1) }, source: "test:foes");
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            nearArmor = Bonuses.Total(near, CFBonusStat.ArmorClass);
            nearAttack = Bonuses.Total(near, CFBonusStat.AttackRoll);
            farArmor = Bonuses.Total(far, CFBonusStat.ArmorClass);
            farAttack = Bonuses.Total(far, CFBonusStat.AttackRoll);
            foeNearSaves = Bonuses.Total(foeNear, CFBonusStat.Saves);
            foeFarSaves = Bonuses.Total(foeFar, CFBonusStat.Saves);
            foeAttack = Bonuses.Total(foeNear, CFBonusStat.AttackRoll);
            var aura = SEntMan.GetComponent<CFAuraComponent>(hero);
            allyRings = new List<int>(aura.AllySizes);
            enemyRings = new List<int>(aura.EnemySizes);
        });

        Assert.Multiple(() =>
        {
            Assert.That(nearArmor, Is.EqualTo(1));
            Assert.That(nearAttack, Is.EqualTo(1));
            Assert.That(farArmor, Is.EqualTo(0), "25 feet away is outside the 15-foot effect.");
            Assert.That(farAttack, Is.EqualTo(1), "And inside the 60-foot one.");
            Assert.That(foeNearSaves, Is.EqualTo(-1));
            Assert.That(foeFarSaves, Is.EqualTo(0));
            Assert.That(foeAttack, Is.EqualTo(0), "What helps allies does not reach an enemy.");
            Assert.That(allyRings, Is.EqualTo(new[] { 15, 60 }), "One border for each size that helps allies.");
            Assert.That(enemyRings, Is.EqualTo(new[] { 15 }), "And one, in the other colour, for what works on enemies.");
        });
    }

    [Test]
    public async Task EffectListsRunOnEnteringLeavingAndInBetween()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, foe = default, ally = default;
        int onEnter = 0, pulsed = 0, afterLeaving = 0, stillAfterLeaving = 0, onReturn = 0, armorInside = 0, attackOutside = 0;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            foe = Spawn("CFAuraFoe", 1);
            ally = Spawn(x: 1);

            // Once as it comes inside, and not again for a minute however often it comes back.
            Auras.Add(hero, new[]
            {
                new CFAuraEffect
                {
                    Affects = CFAuraAffects.Enemies,
                    ImmunitySeconds = 60f,
                    OnEnter = new List<CFEffect> { new CFDamageEffect { Flat = 100, ScaleByDegree = false } },
                },
            }, source: "test:enter");

            // Lists on an ally: one as it comes in, another as it goes.
            Auras.Add(hero, new[]
            {
                new CFAuraEffect
                {
                    Affects = CFAuraAffects.Allies,
                    OnEnter = new List<CFEffect> { new CFBonusEffect { Stat = CFBonusStat.ArmorClass, Value = 1, DurationSeconds = 600f } },
                    OnLeave = new List<CFEffect> { new CFBonusEffect { Stat = CFBonusStat.AttackRoll, Value = 1, DurationSeconds = 600f } },
                },
            }, source: "test:lists");
            Auras.RefreshNow(hero);
            onEnter = Hurt(foe);
            armorInside = Bonuses.Total(ally, CFBonusStat.ArmorClass);

            Auras.Add(hero, new[]
            {
                new CFAuraEffect
                {
                    Affects = CFAuraAffects.Enemies,
                    PulseSeconds = 0.25f,
                    Pulse = new List<CFEffect> { new CFDamageEffect { Flat = 1, ScaleByDegree = false } },
                },
            }, source: "test:pulse");
        });
        await Pair.RunSeconds(1.5f);
        await Server.WaitPost(() =>
        {
            pulsed = Hurt(foe) - onEnter;
            Move(foe, FarAway);
            Move(ally, FarAway);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            afterLeaving = Hurt(foe);
            attackOutside = Bonuses.Total(ally, CFBonusStat.AttackRoll);
        });
        await Pair.RunSeconds(1f);
        await Server.WaitPost(() =>
        {
            stillAfterLeaving = Hurt(foe);
            Auras.Remove(hero, "test:pulse");
            Move(foe, 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() => onReturn = Hurt(foe) - stillAfterLeaving);

        Assert.Multiple(() =>
        {
            Assert.That(onEnter, Is.GreaterThanOrEqualTo(100));
            Assert.That(armorInside, Is.EqualTo(1));
            Assert.That(pulsed, Is.GreaterThanOrEqualTo(3), "It runs again and again on whoever stays inside.");
            Assert.That(stillAfterLeaving, Is.EqualTo(afterLeaving), "Nothing reaches a creature that has left.");
            Assert.That(attackOutside, Is.EqualTo(1));
            Assert.That(onReturn, Is.EqualTo(0), "It came back within the minute.");
        });
    }

    [Test]
    public async Task BlessStaysWithItsCasterAndADispelEndsIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, ally = default;
        int own = 0, atOnce = 0, steppedOut = 0, steppedBack = 0, followed = 0, dispelled = 0, casterAfter = 0;
        List<int> rings = null, ringsAfter = null;
        var found = false;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            ally = Spawn(x: 1);
            var spell = SEntMan.Spawn("CFBless", Robust.Shared.Map.MapCoordinates.Nullspace);
            SEntMan.System<CFEffectSystem>().ResolveArea(spell, hero, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(hero));
            own = Bonuses.Total(hero, CFBonusStat.AttackRoll);
            atOnce = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            rings = new List<int>(SEntMan.GetComponent<CFAuraComponent>(hero).AllySizes);
            Move(ally, FarAway);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            steppedOut = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            Move(ally, 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            steppedBack = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            Move(ally, FarAway);
            Move(hero, FarAway - 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            followed = Bonuses.Total(ally, CFBonusStat.AttackRoll);

            // The caster carries the spell, so that is where a counteract finds it.
            found = SEntMan.System<CFCounteractSystem>().TryDispel(Spawn("CFAuraFoe", 3), hero, 2, 0, d20: 20);
            dispelled = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            casterAfter = Bonuses.Total(hero, CFBonusStat.AttackRoll);
            ringsAfter = new List<int>(SEntMan.GetComponent<CFAuraComponent>(hero).AllySizes);
        });

        Assert.Multiple(() =>
        {
            Assert.That(own, Is.EqualTo(1));
            Assert.That(atOnce, Is.EqualTo(1), "An ally inside has it in the tick it is cast.");
            Assert.That(rings, Is.EqualTo(new[] { 15 }));
            Assert.That(steppedOut, Is.EqualTo(0), "It ends for whoever steps out.");
            Assert.That(steppedBack, Is.EqualTo(1));
            Assert.That(followed, Is.EqualTo(1), "It moves with its caster.");
            Assert.That(found, Is.True);
            Assert.That(dispelled, Is.EqualTo(0));
            Assert.That(casterAfter, Is.EqualTo(0));
            Assert.That(ringsAfter, Is.Empty);
        });
    }

    [Test]
    public async Task BaneIsRolledOnceByEachEnemy()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, weak = default, strong = default, ally = default;
        int weakInside = 0, strongInside = 0, allyInside = 0, weakOutside = 0, weakBack = 0, strongBack = 0;
        List<int> rings = null;
        await Server.WaitPost(() =>
        {
            hero = Spawn();
            ally = Spawn(x: 1);
            weak = Spawn("CFAuraFoe", 1);
            strong = Spawn("CFAuraFoe", 1);
            SEntMan.GetComponent<CFCombatantComponent>(weak).PrintedWill = -100;
            SEntMan.GetComponent<CFCombatantComponent>(strong).PrintedWill = 100;
            var spell = SEntMan.Spawn("CFBane", Robust.Shared.Map.MapCoordinates.Nullspace);
            SEntMan.System<CFEffectSystem>().ResolveArea(spell, hero, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(hero));
            weakInside = Bonuses.Total(weak, CFBonusStat.AttackRoll);
            strongInside = Bonuses.Total(strong, CFBonusStat.AttackRoll);
            allyInside = Bonuses.Total(ally, CFBonusStat.AttackRoll);
            rings = new List<int>(SEntMan.GetComponent<CFAuraComponent>(hero).EnemySizes);
            Move(weak, FarAway);
            Move(strong, FarAway);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            weakOutside = Bonuses.Total(weak, CFBonusStat.AttackRoll);

            // Neither rolls again: the one that failed has it back, and the one that did not stays free of it.
            SEntMan.GetComponent<CFCombatantComponent>(weak).PrintedWill = 100;
            SEntMan.GetComponent<CFCombatantComponent>(strong).PrintedWill = -100;
            Move(weak, 1);
            Move(strong, 1);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitPost(() =>
        {
            weakBack = Bonuses.Total(weak, CFBonusStat.AttackRoll);
            strongBack = Bonuses.Total(strong, CFBonusStat.AttackRoll);
        });

        Assert.Multiple(() =>
        {
            Assert.That(weakInside, Is.EqualTo(-1));
            Assert.That(strongInside, Is.EqualTo(0));
            Assert.That(allyInside, Is.EqualTo(0));
            Assert.That(rings, Is.EqualTo(new[] { 10 }), "Its border is the enemies' colour.");
            Assert.That(weakOutside, Is.EqualTo(0));
            Assert.That(weakBack, Is.EqualTo(-1));
            Assert.That(strongBack, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ShieldsOfTheSpiritNeedAShieldInHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var cancelled = false;
        await Server.WaitPost(() =>
        {
            var hero = Champion();
            var action = SEntMan.Spawn("CFShieldsOfTheSpirit", Robust.Shared.Map.MapCoordinates.Nullspace);
            var attempt = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
            cancelled = attempt.Cancelled;
        });

        Assert.That(cancelled, Is.True);
    }
}
