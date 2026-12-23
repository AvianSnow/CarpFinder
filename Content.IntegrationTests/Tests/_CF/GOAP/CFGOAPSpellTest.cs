using Content.Server.CF.Rest;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Spells;
using Content.Server.CF.Companions;
using Content.Shared.CF.Companions;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GOAP;

/// <summary>
/// What a spell is worth to a brain: healing goes to the ally who needs it most and never to one who is whole,
/// Stabilize is only for the dying, and Bless only when there is a fight.
/// </summary>
[TestFixture]
public sealed class CFGOAPSpellTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: CFMobGiantRat
  id: CFSpellTestRat
  components:
  - type: CFGOAP
    tactics: Beast
    goals: [ KillTarget ]
    actions: [ Strike, Close ]
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
    diesAtZeroHp: false
  - type: CFAbilityScore

- type: goapTactics
  id: CFTestCasterTurns
  turnChaining: true

- type: goapTactics
  id: CFTestCasterSharp
  insight: 1

- type: entity
  parent: CFSpellTestRat
  id: CFSpellTestCaster
  components:
  - type: CFGOAP
    tactics: CFTestCasterTurns
    neverSleeps: true
    goals: [ AidAlly, KillTarget ]
    actions: [ AidTurn, CastTurn, FightTurn ]
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
    diesAtZeroHp: false
    thinkingTimer: 0

- type: entity
  parent: MobHuman
  id: CFSpellTestFoe
  components:
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFSpellTestFoe
  id: CFSpellTestUndead
  components:
  - type: CFVoidHealing
";

    private CFDevMap _map = default!;

    private CFGOAPTacticsSystem Tactics => SEntMan.System<CFGOAPTacticsSystem>();

    private EntityUid Rat(int x, int hp = 100)
    {
        var rat = SEntMan.SpawnAttachedTo("CFSpellTestRat", _map.Local(x, 0));
        SEntMan.GetComponent<CFCombatantComponent>(rat).CurrentHp = hp;
        return rat;
    }

    /// <summary>A rat that casts as a cleric would: Heal, Stabilize, Bless and Divine Lance, with two rank 1 slots.</summary>
    private Entity<CFGOAPComponent> Caster(int x, string id = "CFSpellTestRat")
    {
        var rat = SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
        var book = CFCastingEntries.EnsureMain(SEntMan.EnsureComponent<CFSpellbookComponent>(rat));
        book.Slots = new List<int> { 5, 2 };
        book.Expended = new List<int> { 0, 0 };
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        foreach (var spell in new[] { "Heal", "Stabilize", "Bless", "DivineLance" })
        {
            features.GrantSpell(rat, spell);
        }

        return (rat, SEntMan.GetComponent<CFGOAPComponent>(rat));
    }

    private List<CFGOAPCastChoice> Choices(Entity<CFGOAPComponent> caster)
    {
        var choices = new List<CFGOAPCastChoice>();
        Tactics.CastChoices(caster, choices);
        return choices;
    }

    private string SpellOf(CFGOAPCastChoice choice)
    {
        return SEntMan.GetComponent<CFSpellComponent>(choice.Spell).Spell.Id;
    }

    [Test]
    public async Task HealGoesToTheLowestAlly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var scratched = Rat(2, hp: 90);
            var bleeding = Rat(3, hp: 20);

            var heals = Choices(caster).Where(c => SpellOf(c) == "Heal" && c.Value > 0f).ToList();
            Assert.That(heals, Is.Not.Empty, "Heal is worth casting on someone.");
            Assert.That(heals.MaxBy(c => c.Value).Target, Is.EqualTo(bleeding), "The ally at a fifth of their Hit Points comes first.");
            var onScratched = heals.Where(c => c.Target == scratched).Select(c => c.Value).DefaultIfEmpty(0f).Max();
            var onBleeding = heals.Where(c => c.Target == bleeding).Max(c => c.Value);
            Assert.That(onBleeding, Is.GreaterThan(onScratched * 3f), "A scratch is hardly worth a slot.");
        });
    }

    [Test]
    public async Task AFullAllyIsNotHealed()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var whole = Rat(2);
            Assert.That(Choices(caster).Where(c => SpellOf(c) == "Heal" && c.Target == whole && c.Value > 0f), Is.Empty);
        });
    }

    [Test]
    public async Task StabilizeIsForTheDying()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var hurt = Rat(2, hp: 40);
            var dying = Rat(3);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(dying);
            SEntMan.System<CFDyingSystem>().KnockOut(dying, combat, fromCriticalHit: false);
            Assume.That(combat.Dying, Is.GreaterThan(0), "The rat is dying.");

            var stabilize = Choices(caster).Where(c => SpellOf(c) == "Stabilize" && c.Value > 0f).ToList();
            Assert.That(stabilize.Select(c => c.Target), Is.EquivalentTo(new EntityUid?[] { dying }),
                "Only the dying need Stabilize.");
            Assert.That(stabilize[0].Value, Is.GreaterThan(Choices(caster).Where(c => c.Target == hurt).Select(c => c.Value).DefaultIfEmpty(0f).Max()),
                "Saving a life comes before topping up the hurt.");
        });
    }

    [Test]
    public async Task BlessOnlyInAFight()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            Rat(1);
            Assert.That(Choices(caster).Where(c => SpellOf(c) == "Bless" && c.Value > 0f), Is.Empty, "Nobody to fight, nothing to bless.");

            var foe = SEntMan.SpawnAttachedTo("CFSpellTestFoe", _map.Local(5, 0));
            caster.Comp.Target = foe;
            caster.Comp.Facts |= (ulong) CFGOAPFact.TargetVisible;
            Assert.That(Choices(caster).Where(c => SpellOf(c) == "Bless" && c.Value > 0f), Is.Not.Empty, "With a foe in sight, a blessing helps.");
        });
    }

    private int Hp(EntityUid mob) => SEntMan.GetComponent<CFCombatantComponent>(mob).CurrentHp;

    [Test]
    public async Task TheCasterHealsTheLowestAlly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid scratched = default, bleeding = default;
        await Server.WaitPost(() =>
        {
            Caster(0, "CFSpellTestCaster");
            scratched = Rat(2, hp: 90);
            bleeding = Rat(3, hp: 20);
        });

        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hp(bleeding), Is.GreaterThan(20), "The ally at a fifth of their Hit Points is healed.");
            Assert.That(Hp(scratched), Is.EqualTo(90), "The scratched one is left for later.");
        });
    }

    [Test]
    public async Task TheCasterStabilizesADyingAlly()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        CFCombatantComponent combat = default;
        await Server.WaitPost(() =>
        {
            Caster(0, "CFSpellTestCaster");
            var dying = Rat(2);
            combat = SEntMan.GetComponent<CFCombatantComponent>(dying);
            SEntMan.System<CFDyingSystem>().KnockOut(dying, combat, fromCriticalHit: false);
        });

        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.That(combat.Dying, Is.EqualTo(0), "Brought back from dying."));
    }

    [Test]
    public async Task ACasterFightsFromRange()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid caster = default, foe = default;
        await Server.WaitPost(() =>
        {
            caster = Caster(0, "CFSpellTestCaster");
            foe = SEntMan.SpawnAttachedTo("CFSpellTestFoe", _map.Local(6, 0));
            SEntMan.GetComponent<CFCombatantComponent>(foe).ArmorClass = 5;
        });

        await RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hp(foe), Is.LessThan(100), "Divine Lance reaches it across the room.");
            var xform = SEntMan.System<SharedTransformSystem>();
            var apart = (xform.GetWorldPosition(foe) - xform.GetWorldPosition(caster)).Length();
            Assert.That(apart, Is.GreaterThan(2f), "It casts from where it stands.");
        });
    }

    [Test]
    public async Task SaveSpellsKeepsSlots()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var companion = SEntMan.EnsureComponent<CFCompanionComponent>(caster);
            var bleeding = Rat(2, hp: 20);
            Assert.That(Tactics.FriendsNeedAid(caster), "A badly hurt friend is worth a slot.");

            companion.SaveSpells = true;
            Assert.That(Tactics.FriendsNeedAid(caster), Is.False, "Saving its spells, it lets a slot be.");

            var dying = SEntMan.GetComponent<CFCombatantComponent>(bleeding);
            SEntMan.System<CFDyingSystem>().KnockOut(bleeding, dying, fromCriticalHit: false);
            Assert.That(Tactics.FriendsNeedAid(caster), "A dying friend is worth any slot.");
            var heal = Choices(caster).Where(c => SpellOf(c) == "Heal" && c.Target == bleeding).Max(c => c.Value);
            Assert.That(heal, Is.GreaterThan(0.5f), "With a friend dying, the slot costs what it always does.");
        });
    }

    [Test]
    public async Task OnlyACasterHasTheSaveSpellsVerb()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFSpellTestFoe", _map.Local(-1, 0));
            var caster = Caster(0);
            var plain = Rat(1);
            var companions = SEntMan.System<CFCompanionSystem>();
            companions.Bind(master, caster);
            companions.Bind(master, plain);

            Verb SaveVerb(EntityUid companion) => SEntMan.System<SharedVerbSystem>()
                .GetLocalVerbs(companion, master, typeof(Verb))
                .FirstOrDefault(v => v.Text == Loc.GetString("cf-companion-save-spells"));

            Assert.That(SaveVerb(plain), Is.Null, "Nothing to save without spells.");
            var verb = SaveVerb(caster);
            Assert.That(verb, Is.Not.Null);
            verb.Act();
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(caster).SaveSpells, "The verb switches it on.");
            SaveVerb(caster).Act();
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(caster).SaveSpells, Is.False, "And off again.");
        });
    }

    private EntityUid Foe(Entity<CFGOAPComponent> caster, int x, string id = "CFSpellTestFoe")
    {
        var foe = SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));
        caster.Comp.Target = foe;
        caster.Comp.Facts |= (ulong) CFGOAPFact.TargetVisible;
        return foe;
    }

    [Test]
    public async Task PyroChecksTheConeAgainWhenAnAllyMovesIntoIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFGoblinPyro", _map.Local(0, 0));
            Entity<CFGOAPComponent> pyro = (uid, SEntMan.GetComponent<CFGOAPComponent>(uid));
            var foe = Foe(pyro, 3);
            var book = SEntMan.GetComponent<CFSpellbookComponent>(uid).Entries.Single();
            Assert.That(book.Slots[1], Is.EqualTo(3));
            Assert.That(book.Prepared, Is.False);
            var stats = CFCasting.Spellcasting(Server.ProtoMan, SEntMan.GetComponent<CFCombatantComponent>(uid),
                SEntMan.GetComponent<CFAbilityScoreComponent>(uid), book);
            Assert.That(stats.AttackBonus, Is.EqualTo(6));
            Assert.That(stats.Dc, Is.EqualTo(16));
            var cone = Choices(pyro).Single(c => SpellOf(c) == "BreatheFire");
            Assert.That(cone.Target, Is.EqualTo(foe));
            Assert.That(Tactics.CanStillAim(uid, cone.Spell, foe));
            Rat(1);
            Assert.That(Tactics.CanStillAim(uid, cone.Spell, foe), Is.False);
            Assert.That(Choices(pyro).Select(SpellOf), Does.Not.Contain("BreatheFire"));
            Assert.That(book.Expended[1], Is.Zero);
        });
    }

    [Test]
    public async Task PyroUsesIgnitionBeyondTheConeAndRejectsLostTargets()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo("CFGoblinPyro", _map.Local(0, 0));
            Entity<CFGOAPComponent> pyro = (uid, SEntMan.GetComponent<CFGOAPComponent>(uid));
            var foe = Foe(pyro, 5);
            var choices = Choices(pyro);
            Assert.That(choices.Select(SpellOf), Does.Not.Contain("BreatheFire"));
            var bolt = choices.Single(c => SpellOf(c) == "Ignition");
            Assert.That(bolt.Target, Is.EqualTo(foe));
            Assert.That(Tactics.CanStillAim(uid, bolt.Spell, foe));
            pyro.Comp.Facts &= ~(ulong) CFGOAPFact.TargetVisible;
            Assert.That(Tactics.CanStillAim(uid, bolt.Spell, foe), Is.False);
            Assert.That(Choices(pyro).Select(SpellOf), Does.Not.Contain("Ignition"));
        });
    }

    [Test]
    public async Task HarmfulSpellsGoOnlyAtItsFoe()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var bystander = SEntMan.SpawnAttachedTo("CFSpellTestFoe", _map.Local(2, 0));
            var foe = Foe(caster, 4);
            var lances = Choices(caster).Where(c => SpellOf(c) == "DivineLance" && c.Value > 0f).ToList();
            Assert.That(lances, Is.Not.Empty);
            Assert.That(lances.Select(c => c.Target), Is.All.EqualTo(foe),
                "It fights the creature it chose, as its Strikes do, not whoever else it could harm.");
            Assert.That(lances.Select(c => c.Target), Has.None.EqualTo(bystander));
        });
    }

    [Test]
    public async Task SpellDamageCountsItsMisses()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            caster.Comp.Tactics = "CFTestCasterSharp";
            var foe = Foe(caster, 3);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            float Lance() => Choices(caster).Where(c => SpellOf(c) == "DivineLance").Max(c => c.Value);

            combat.ArmorClass = 5;
            var easy = Lance();
            combat.ArmorClass = 40;
            var hard = Choices(caster).Where(c => SpellOf(c) == "DivineLance").Select(c => c.Value).DefaultIfEmpty(0f).Max();
            Assert.That(hard, Is.LessThan(easy * 0.5f), "A spell attack that will likely miss is worth little.");
        });
    }

    [Test]
    public async Task HarmIsWorthItsDiceAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(0);
            var undead = Foe(caster, 1, "CFSpellTestUndead");
            var heals = Choices(caster).Where(c => SpellOf(c) == "Heal" && c.Target == undead).ToList();
            var touch = heals.Single(c => c.Mode == 1);
            var far = heals.Single(c => c.Mode == 2);
            Assert.That(far.Value * far.Actions, Is.EqualTo(touch.Value * touch.Actions).Within(0.01f),
                "Heal's extra 8 is healing: against the undead both deal 1d8.");
        });
    }

    [Test]
    public async Task AMastersRestRestsItsCompanion()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFSpellTestFoe", _map.Local(-1, 0));
            var caster = Caster(0);
            SEntMan.System<CFCompanionSystem>().Bind(master, caster);
            var book = CFCastingEntries.Main(SEntMan.GetComponent<CFSpellbookComponent>(caster))!;
            book.Expended[1] = 2;
            SEntMan.GetComponent<CFCombatantComponent>(caster).CurrentHp = 10;

            SEntMan.System<CFLongRestSystem>().LongRest(master);
            Assert.That(book.Expended[1], Is.EqualTo(0), "Its slots come back with its master's night.");
            Assert.That(Hp(caster), Is.EqualTo(SEntMan.GetComponent<CFCombatantComponent>(caster).MaxHp));
        });
    }
}
