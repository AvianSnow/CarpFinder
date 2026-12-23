using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GOAP;

[TestFixture]
public sealed class CFMonsterCasterTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFMonsterCasterTestFoe
  components:
  - type: CFCombatant
    level: 1
    maxHp: 100
    currentHp: 100
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
";

    private Entity<ActionComponent> Spell(EntityUid caster, string id)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(caster)
            .Single(a => SEntMan.TryGetComponent(a, out CFSpellComponent spell) && spell.Spell.Id == id);
    }

    private List<CFGOAPCastChoice> Choices(EntityUid caster)
    {
        var choices = new List<CFGOAPCastChoice>();
        SEntMan.System<CFGOAPTacticsSystem>().CastChoices((caster, SEntMan.GetComponent<CFGOAPComponent>(caster)), choices);
        return choices;
    }

    private CFCastingEntry CheckBook(EntityUid caster, int dc, int slots, CFSpellTradition tradition)
    {
        var book = SEntMan.GetComponent<CFSpellbookComponent>(caster).Entries.Single();
        var stats = CFCasting.Spellcasting(Server.ProtoMan, SEntMan.GetComponent<CFCombatantComponent>(caster),
            SEntMan.GetComponent<CFAbilityScoreComponent>(caster), book);
        Assert.That(stats.Dc, Is.EqualTo(dc));
        Assert.That(stats.AttackBonus, Is.EqualTo(dc - 10));
        Assert.That(book.Tradition, Is.EqualTo(tradition));
        Assert.That(book.Slots[1], Is.EqualTo(slots));
        Assert.That(book.Prepared, Is.False);
        foreach (var spell in book.Repertoire)
            Spell(caster, spell.Id);
        return book;
    }

    [Test]
    public async Task TelekineticHandMovesOnlyALightLooseItemWithinTwentyFeet()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 7, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinPyro", map.Local(0, 0));
            var item = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", map.Local(1, 0));
            var bulk = SEntMan.EnsureComponent<CFBulkComponent>(item);
            var hand = SEntMan.System<CFTelekineticHandSystem>();
            bulk.Bulk = 1f;
            Assert.That(hand.CanLift(caster, item), Is.False);
            Assert.That(hand.CanLift(caster, caster), Is.False);
            bulk.Bulk = 0.1f;
            Assert.That(hand.CanLift(caster, item));
            var actions = SEntMan.System<SharedActionsSystem>();
            actions.PerformAction(caster, Spell(caster, "TelekineticHand"), new CFSpellCastTargetEvent { Target = item });
            var move = actions.GetActions(caster).Single(a => SEntMan.HasComponent<CFMoveObjectComponent>(a));
            var transform = SEntMan.System<SharedTransformSystem>();
            actions.PerformAction(caster, move, new CFMoveObjectEvent { Target = map.Local(6, 0) });
            Assert.That(transform.GetMapCoordinates(item), Is.EqualTo(transform.ToMapCoordinates(map.Local(1, 0))));
            actions.PerformAction(caster, move, new CFMoveObjectEvent { Target = map.Local(4, 0) });
            Assert.That(transform.GetMapCoordinates(item), Is.EqualTo(transform.ToMapCoordinates(map.Local(4, 0))));
        });
    }

    [Test]
    public async Task WarChanterSpendsAnOccultSlotOnAnInjuredAlly()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(0, 0));
            var ally = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var book = CheckBook(caster, 17, 2, CFSpellTradition.Occult);
            var hp = SEntMan.GetComponent<CFCombatantComponent>(ally);
            var soothe = Spell(caster, "Soothe");
            Assert.That(Choices(caster).Any(c => c.Spell == soothe.Owner), Is.False);
            hp.CurrentHp = 1;
            Assert.That(Choices(caster).Single(c => c.Spell == soothe.Owner).Target, Is.EqualTo(ally));
            SEntMan.System<SharedActionsSystem>().PerformAction(caster, soothe, new CFSpellCastTargetEvent { Target = ally });
            Assert.That(hp.CurrentHp, Is.InRange(6, 15));
            Assert.That(book.Expended[1], Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ControlAndPersistentDamageOnlyCountForWhatTheyAdd()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinPyro", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFMonsterCasterTestFoe", map.Local(4, 0));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(caster);
            brain.Target = foe;
            brain.Facts |= (ulong) CFGOAPFact.TargetVisible;
            var vine = Spell(caster, "TangleVine").Owner;
            var fire = Spell(caster, "Ignition").Owner;
            float Value(EntityUid action) => Choices(caster).Single(c => c.Spell == action).Value;

            var control = Value(vine);
            var immunity = SEntMan.EnsureComponent<CFConditionImmunityComponent>(foe);
            immunity.Conditions.Add(CFConditionKind.Immobilized);
            var damageOnly = Value(vine);
            Assert.That(damageOnly, Is.LessThan(control));
            immunity.Conditions.Remove(CFConditionKind.Immobilized);
            SEntMan.System<CFConditionSystem>().ApplyImmobilized(foe, 6f);
            Assert.That(Value(vine), Is.EqualTo(damageOnly));

            var immediate = Value(fire);
            var effects = SEntMan.GetComponent<CFDegreeEffectsComponent>(fire);
            effects.CriticalSuccess.Add(new CFDamageEffect
            {
                DamageType = "Fire",
                PersistentFlat = 3,
                ScaleByDegree = false,
            });
            Assert.That(Value(fire), Is.GreaterThan(immediate));
            var bonuses = SEntMan.System<CFBonusSystem>();
            bonuses.AddPersistent(foe, "Fire", 0, 6, 4, caster);
            Assert.That(Value(fire), Is.EqualTo(immediate));
            bonuses.AddResistance(foe, "Fire", 100, false, 60f);
            Assert.That(Choices(caster).Any(c => c.Spell == fire), Is.False);
            Assert.That(SEntMan.System<CFGOAPTacticsSystem>().CanStillAim(caster, fire, foe), Is.False);
            Assert.That(Value(vine), Is.Positive);
        });
    }

    [Test]
    public async Task PyroCanPlanARangedSpellFromShelterWithoutABow()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinPyro", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFMonsterCasterTestFoe", map.Local(3, 0));
            SEntMan.SpawnAtPosition("WallSolid", map.Local(2, 1));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(caster);
            brain.Target = foe;
            brain.Facts = (ulong) CFGOAPFact.TargetVisible;
            var options = new List<CFGOAPTurnOption>();
            SEntMan.System<CFGOAPTacticsSystem>().TurnOptions((caster, brain), options);
            var stride = options.Single(o => o.Part == CFGOAPTurnPart.Stride);
            var fire = Spell(caster, "Ignition").Owner;
            var bolt = options.Single(o => o.Cast?.Spell == fire);
            Assert.That(bolt.CastFromCover, Is.True);
            var plan = new List<CFGOAPTurnOption>();
            Assert.That(CFGOAPTurnPlanner.TryPlan(3, 0, new[] { bolt, stride }, plan, out _), Is.True);
            Assert.That(plan, Is.EqualTo(new[] { stride, bolt }));
        });
    }

    [Test]
    public async Task WarSongNeedsALegalListenerWithoutAnExistingPenalty()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 6, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFMonsterCasterTestFoe", map.Local(3, 0));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(caster);
            brain.Target = foe;
            brain.Facts |= (ulong) CFGOAPFact.TargetVisible;
            var options = new List<CFGOAPTurnOption>();
            bool Song()
            {
                SEntMan.System<CFGOAPTacticsSystem>().TurnOptions((caster, brain), options);
                return options.Any(o => o.Ability is { } action && SEntMan.HasComponent<CFGoblinWarSongComponent>(action));
            }
            Assert.That(Song(), Is.True);
            var immunity = SEntMan.EnsureComponent<CFWarSongImmunityComponent>(foe);
            immunity.Until = TimeSpan.MaxValue;
            Assert.That(Song(), Is.False);
            immunity.Until = TimeSpan.Zero;
            SEntMan.System<CFBonusSystem>().AddBonus(foe, CFBonusStat.Will, CFBonusType.Status, -1, 6f, source: "goblin-song");
            Assert.That(Song(), Is.False);
        });
    }

    [Test]
    public async Task CavernMageAimsRubbleAndSpendsAPrimalSlot()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 5, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFKoboldCavernMage", map.Local(0, 0));
            var book = CheckBook(caster, 18, 4, CFSpellTradition.Primal);
            var foe = SEntMan.SpawnAttachedTo("CFMonsterCasterTestFoe", map.Local(2, 0));
            var brain = SEntMan.GetComponent<CFGOAPComponent>(caster);
            brain.Target = foe;
            brain.Facts |= (ulong) CFGOAPFact.TargetVisible;
            var rubble = Spell(caster, "PummelingRubble");
            Assert.That(Choices(caster).Single(c => c.Spell == rubble.Owner).Target, Is.EqualTo(foe));
            var check = SEntMan.GetComponent<CFCheckComponent>(rubble);
            check.DcSource = CFDcSource.Fixed;
            check.FixedDc = 100;
            SEntMan.System<SharedActionsSystem>().PerformAction(caster, rubble, new CFSpellCastAreaEvent { Target = map.Local(2, 0) });
            Assert.That(book.Expended[1], Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(foe).CurrentHp, Is.LessThan(100));
        });
    }
}
