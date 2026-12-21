using Content.Shared.CF.Classes;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Rest;
using Robust.Shared.Prototypes;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>Spell slots follow each class's table as a caster levels, and the spells picked for them arrive with them.</summary>
[TestFixture]
[TestOf(typeof(CFCharacterSpawnSystem))]
public sealed class CFSpellSlotTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSpellSlotHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 10
    currentHp: 10
  - type: CFAbilityScore
  - type: CFExperience
";

    private CFDevMap _map = default!;

    private static CFSpellPick Pick(int rank, int index, string spell)
    {
        return new CFSpellPick { Rank = rank, Index = index, Spell = spell };
    }

    private static List<CFSpellPick> Picks()
    {
        return new List<CFSpellPick>
        {
            Pick(1, 0, "Sleep"),
            Pick(1, 1, "Grease"),
            Pick(1, 2, "ForceBarrage"),
            Pick(2, 0, "Blur"),
            Pick(2, 1, "Invisibility"),
            Pick(3, 0, "Haste"),
            Pick(3, 1, "Fireball"),
        };
    }

    private EntityUid Caster(string cls, List<CFSpellPick> picks = null)
    {
        var hero = SEntMan.SpawnAttachedTo("CFSpellSlotHero", _map.Local(0, 0));
        var build = new CFCharacterBuildData { Class = cls, Spells = picks ?? Picks() };
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
        return hero;
    }

    private void LevelTo(EntityUid hero, int level)
    {
        var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
        SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, (level - combat.Level) * CFExperienceComponent.XpPerLevel);
        Assert.That(combat.Level, Is.EqualTo(level));
    }

    private bool Knows(EntityUid hero, string action)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Any(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action);
    }

    private CFCastingEntry Book(EntityUid hero) => CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));

    [TestCase("Wizard", new[] { 3, 3, 2 })]
    [TestCase("Cleric", new[] { 3, 3, 2 })]
    [TestCase("Druid", new[] { 3, 3, 2 })]
    [TestCase("Witch", new[] { 3, 3, 2 })]
    [TestCase("Bard", new[] { 3, 3, 2 })]
    [TestCase("Sorcerer", new[] { 4, 4, 3 })]
    [TestCase("Oracle", new[] { 4, 4, 3 })]
    [TestCase("Animist", new[] { 2, 2, 1 })]
    [TestCase("Magus", new[] { 2, 2, 1 })]
    [TestCase("Necromancer", new[] { 2, 2, 1 })]
    [TestCase("Psychic", new[] { 2, 2, 1 })]
    [TestCase("Summoner", new[] { 2, 2, 1 })]
    public async Task EachCasterReachesItsTableThroughTen(string cls, int[] expected)
    {
        await Server.WaitAssertion(() =>
        {
            var casting = Server.ProtoMan.Index<CFClassPrototype>(cls).Spellcasting;
            Assert.That(casting, Is.Not.Null);
            Assert.That(casting!.SlotsAt(5), Is.EqualTo(expected));
            Assert.That(casting.SlotsAt(6), Is.EqualTo(Enumerable.Repeat(expected[0], 3)));
            Assert.That(casting.SlotsAt(7), Is.EqualTo(expected.Prepend(expected[0])));
            Assert.That(casting.SlotsAt(8), Is.EqualTo(Enumerable.Repeat(expected[0], 4)));
            Assert.That(casting.SlotsAt(9), Is.EqualTo(expected.Prepend(expected[0]).Prepend(expected[0])));
            Assert.That(casting.SlotsAt(10), Is.EqualTo(Enumerable.Repeat(expected[0], 5)));
        });
    }

    [Test]
    public async Task APreparedCasterGainsSlotsAndTheirSpells()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Wizard");
            var book = Book(hero);
            Assert.That(book.Slots, Is.EqualTo(new[] { 5, 2 }));
            Assert.That(book.PreparedSlots, Has.Count.EqualTo(2));
            Assert.That(Knows(hero, "CFForceBarrage"), Is.False, "the third rank 1 pick waits for level 2");
            Assert.That(Knows(hero, "CFBlur"), Is.False, "rank 2 waits for level 3");

            LevelTo(hero, 3);
            Assert.That(book.Slots, Is.EqualTo(new[] { 5, 3, 2 }));
            Assert.That(book.PreparedSlots, Has.Count.EqualTo(5));
            Assert.That(book.PlannedSlots, Has.Count.EqualTo(5));
            Assert.That(book.PreparableSlots, Is.EqualTo(new[] { 5, 3, 2 }));
            Assert.That(Knows(hero, "CFForceBarrage"), Is.True);
            Assert.That(Knows(hero, "CFBlur"), Is.True);
            Assert.That(Knows(hero, "CFHaste"), Is.False, "rank 3 waits for level 5");

            LevelTo(hero, 5);
            Assert.That(book.Slots, Is.EqualTo(new[] { 5, 3, 3, 2 }));
            Assert.That(Knows(hero, "CFFireball"), Is.True);
            Assert.That(book.Expended.Count, Is.GreaterThanOrEqualTo(book.Slots.Count));
        });
    }

    [Test]
    public async Task ASpontaneousCasterGainsSlotsThatCanBeSpent()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Sorcerer");
            var book = Book(hero);
            Assert.That(book.Slots, Is.EqualTo(new[] { 5, 3 }));
            Assert.That(book.Prepared, Is.False);

            LevelTo(hero, 3);
            Assert.That(book.Slots, Is.EqualTo(new[] { 5, 4, 3 }));
            Assert.That(Knows(hero, "CFBlur"), Is.True);

            var spell = SEntMan.System<CFSpellSystem>();
            var blur = SEntMan.System<SharedActionsSystem>().GetActions(hero)
                .First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFBlur");
            Entity<CFSpellComponent> comp = (blur, SEntMan.GetComponent<CFSpellComponent>(blur));
            Assert.That(spell.HasSlot(hero, comp), Is.True);

            book.Expended[2] = 3;
            Assert.That(spell.HasSlot(hero, comp), Is.False, "a rank 2 spell uses the rank 2 slots");
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task EvolutionSharesOneSlotAndKeepsOrdinaryCastsSeparate(bool primal)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("CFSpellSlotHero", _map.Local(0, 0));
            var build = new CFCharacterBuildData { Class = "Sorcerer" };
            build.ClassChoices.Add(primal ? "BloodlineFey" : "BloodlineAngelic");
            if (primal)
                build.Spells.Add(Pick(1, 0, "SummonAnimal"));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
            LevelTo(hero, 4);
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var book = Book(hero);
            ProtoId<CFFeatPrototype> divineFeat = "CFDivineEvolution";
            ProtoId<CFFeatPrototype> primalFeat = "CFPrimalEvolution";
            features.ApplyFeat(hero, Server.ProtoMan.Index(primal ? divineFeat : primalFeat));
            Assert.That(book.EvolutionSpells, Is.Empty, "A bloodline cannot use the other tradition's slot.");
            features.ApplyFeat(hero, Server.ProtoMan.Index(primal ? primalFeat : divineFeat));
            Assert.That(CFPreparedSpells.EvolutionRank(book), Is.EqualTo(2));

            var magic = SEntMan.System<CFSpellSystem>();
            var known = Action(hero, primal ? "CFSummonAnimal" : "CFHeal");
            var extra = Action(hero, primal ? "CFSummonPlantOrFungus" : "CFHarm");
            Assert.That(CFPreparedSpells.CastableRanks(book, known.Comp.Spell, 1), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(CFPreparedSpells.CastableRanks(book, extra.Comp.Spell, 1), Is.EqualTo(new[] { 2 }));
            known.Comp.ChosenRank = 1;
            Assert.That(magic.TrySpend(hero, known));
            Assert.That(book.Expended[1], Is.EqualTo(1));
            Assert.That(book.EvolutionSpent, Is.False);
            Assert.That(magic.TrySpend(hero, extra));
            Assert.That(extra.Comp.CastRank, Is.EqualTo(2));
            Assert.That(book.Expended[2], Is.Zero);
            Assert.That(magic.HasSlot(hero, extra), Is.False);
            Assert.That(magic.TrySpend(hero, extra), Is.False, "A granted action cannot spend unlearned ordinary slots.");
            Assert.That(CFPreparedSpells.CastableRanks(book, known.Comp.Spell, 1), Is.EqualTo(new[] { 1 }));

            LevelTo(hero, 10);
            Assert.That(magic.HasSlot(hero, extra), Is.False, "Leveling does not renew the slot.");
            SEntMan.System<CFLongRestSystem>().LongRest(hero);
            book.Expended[5] = book.Slots[5];
            Assert.That(magic.TrySpend(hero, known));
            Assert.That(known.Comp.CastRank, Is.EqualTo(5));
            Assert.That(magic.HasSlot(hero, extra), Is.False, "Both spells share a slot.");
            Assert.That(book.Expended[5], Is.EqualTo(book.Slots[5]));
        });
    }

    [Test]
    public async Task DivineFontsExtraSlotsSurviveLevellingUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Cleric", new List<CFSpellPick> { Pick(1, 0, "Bless"), Pick(1, 1, "Bless") });
            var book = Book(hero);
            var font = book.Slots[1] - 2;
            Assert.That(font, Is.EqualTo(SEntMan.GetComponent<CFDivineFontComponent>(hero).FontSlots));
            Assert.That(font, Is.GreaterThan(0));

            LevelTo(hero, 3);
            Assert.That(book.Slots[1], Is.EqualTo(3), "The font moved up.");
            Assert.That(book.Slots[2], Is.EqualTo(2 + font));
            Assert.That(book.PreparableSlots, Is.EqualTo(new[] { 5, 3, 2 }));

            // Two rank 1 charges are Bless, so rank 1's third slot is free as well.
            Assert.That(CFPreparedSpells.CastableRanks(book, "Heal", 1), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(CFPreparedSpells.Spend(book, "Heal", 1), Is.EqualTo(2), "Highest first, so Heal is heightened.");
        });
    }

    [Test]
    public async Task DivineFontGivesTheFontSpellToCast()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Cleric", new List<CFSpellPick> { Pick(1, 0, "Bless"), Pick(1, 1, "Bless") });
            Assert.That(Knows(hero, "CFHeal"), "The font's slots are for Heal, so the Cleric can cast it.");
        });
    }

    [Test]
    public async Task AnimistApparitionSlotsFollowTheirOwnTable()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Animist", new List<CFSpellPick>());
            var book = Book(hero);
            Assert.That(CFApparitions.Total(SEntMan.GetComponent<CFApparitionsComponent>(hero), 1), Is.EqualTo(1));

            LevelTo(hero, 2);
            Assert.That(CFApparitions.Total(SEntMan.GetComponent<CFApparitionsComponent>(hero), 1), Is.EqualTo(1));

            LevelTo(hero, 5);
            Assert.Multiple(() =>
            {
                Assert.That(CFApparitions.Total(SEntMan.GetComponent<CFApparitionsComponent>(hero), 1), Is.EqualTo(1));
                Assert.That(CFApparitions.Total(SEntMan.GetComponent<CFApparitionsComponent>(hero), 2), Is.EqualTo(1));
                Assert.That(CFApparitions.Total(SEntMan.GetComponent<CFApparitionsComponent>(hero), 3), Is.EqualTo(1));
            });
        });
    }

    private Entity<CFSpellComponent> Action(EntityUid hero, string id)
    {
        var action = SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id);
        return (action, SEntMan.GetComponent<CFSpellComponent>(action));
    }

    [Test]
    public async Task AClericCanTreatTheirOwnDiseaseWithoutChangingPoison()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster("Cleric", new List<CFSpellPick> { Pick(2, 0, "CleanseAffliction") });
            LevelTo(caster, 3);
            var active = SEntMan.EnsureComponent<CFAfflictionsComponent>(caster).Active;
            active.Add(new CFActiveAffliction { Id = "PutridPlague", Stage = 3 });
            active.Add(new CFActiveAffliction { Id = "GiantViperVenom", Stage = 2 });
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = Action(caster, "CFCleanseAffliction");
            SEntMan.GetComponent<CFModeChoiceComponent>(action.Owner).Chosen = 2;
            var cast = actions.GetActions(caster).Single(a => a.Owner == action.Owner);
            actions.PerformAction(caster, cast, new CFSpellCastTargetEvent { Target = caster });
            Assert.That(Book(caster).Expended[2], Is.EqualTo(1));
            Assert.That(active[0].Stage, Is.EqualTo(2));
            Assert.That(active[0].CleansedStage);
            Assert.That(active[1].Stage, Is.EqualTo(2));
            Assert.That(active[1].CleansedStage, Is.False);
        });
    }

    [Test]
    public async Task ASeventhLevelWizardCanPrepareCastAndDismissConfusion()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster("Wizard", new List<CFSpellPick> { Pick(4, 0, "Confusion") });
            LevelTo(caster, 6);
            Assert.That(Knows(caster, "CFConfusion"), Is.False);
            LevelTo(caster, 7);
            Assert.That(Knows(caster, "CFConfusion"));
            var foe = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(foe).PrintedWill = -100;
            var actions = SEntMan.System<SharedActionsSystem>();
            var action = Action(caster, "CFConfusion");
            var cast = actions.GetActions(caster).Single(a => a.Owner == action.Owner);
            actions.PerformAction(caster, cast, new CFSpellCastTargetEvent { Target = foe });
            Assert.That(Book(caster).Expended[4], Is.EqualTo(1));
            var conditions = SEntMan.System<CFConditionSystem>();
            Assert.That(conditions.IsConfused(foe));
            var dismiss = actions.GetActions(caster).Single(a => SEntMan.HasComponent<CFDismissConfusionActionComponent>(a.Owner));
            actions.PerformAction(caster, dismiss, new CFActivityInstantEvent());
            Assert.That(conditions.IsConfused(foe), Is.False);
        });
    }

    [TestCase("Wizard", true)]
    [TestCase("Bard", true)]
    [TestCase("Cleric", false)]
    [TestCase("Druid", false)]
    public async Task ConfusionIsArcaneOrOccult(string cls, bool allowed)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var caster = Caster(cls, new List<CFSpellPick> { Pick(4, 0, "Confusion") });
            LevelTo(caster, 7);
            Assert.That(Knows(caster, "CFConfusion"), Is.EqualTo(allowed));
        });
    }

    [Test]
    public async Task APreparedSpellResolvesAtItsSlotHighestFirst()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Wizard", new List<CFSpellPick> { Pick(1, 0, "BreatheFire"), Pick(2, 0, "BreatheFire") });
            LevelTo(hero, 3);
            var spells = SEntMan.System<CFSpellSystem>();
            var action = Action(hero, "CFBreatheFire");
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));

            Assert.That(spells.TrySpend(hero, action));
            Assert.That(action.Comp.ResolvedRank, Is.EqualTo(2));
            Assert.That(book.Expended[2], Is.EqualTo(1));
            Assert.That(book.Expended[1], Is.Zero);

            var context = new CFEffectContextEvent(hero);
            SEntMan.EventBus.RaiseLocalEvent(action.Owner, ref context);
            Assert.That(context.Rank, Is.EqualTo(2), "This is what the effects read.");

            Assert.That(spells.TrySpend(hero, action));
            Assert.That(action.Comp.ResolvedRank, Is.EqualTo(1));
            Assert.That(spells.HasSlot(hero, action), Is.False, "Both charges are spent.");
        });
    }

    [Test]
    public async Task ASpontaneousSpellUsesTheHighestRankItIsKnownAt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Sorcerer", new List<CFSpellPick>
            {
                Pick(1, 0, "BreatheFire"),
                Pick(2, 0, "BreatheFire"),
                Pick(2, 1, "Sleep"),
            });
            LevelTo(hero, 3);
            var spells = SEntMan.System<CFSpellSystem>();
            var fire = Action(hero, "CFBreatheFire");
            var sleep = Action(hero, "CFSleep");
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));

            Assert.That(spells.TrySpend(hero, fire));
            Assert.That(fire.Comp.ResolvedRank, Is.EqualTo(2));

            while (book.Expended[2] < book.Slots[2])
                book.Expended[2]++;

            Assert.That(spells.TrySpend(hero, fire));
            Assert.That(fire.Comp.ResolvedRank, Is.EqualTo(1), "Rank 2 is used up, and it is known at rank 1 as well.");
            Assert.That(spells.HasSlot(hero, sleep), Is.False, "Sleep is only known at rank 2, so a rank 1 slot cannot cast it.");
        });
    }

    [Test]
    public async Task APickedRankIsUsedAndAnImpossibleOneIsIgnored()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Wizard", new List<CFSpellPick> { Pick(1, 0, "BreatheFire"), Pick(2, 0, "BreatheFire"), Pick(2, 1, "BreatheFire") });
            LevelTo(hero, 3);
            var spells = SEntMan.System<CFSpellSystem>();
            var action = Action(hero, "CFBreatheFire");
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));
            Assert.That(CFPreparedSpells.CastableRanks(book, "BreatheFire", 1), Is.EqualTo(new[] { 1, 2 }));

            action.Comp.ChosenRank = 1;
            Assert.That(spells.TrySpend(hero, action));
            Assert.That(action.Comp.ResolvedRank, Is.EqualTo(1));
            Assert.That(action.Comp.ChosenRank, Is.Zero, "The next cast asks again.");
            Assert.That(CFPreparedSpells.CastableRanks(book, "BreatheFire", 1), Is.EqualTo(new[] { 2 }));

            action.Comp.ChosenRank = 9;
            Assert.That(spells.TrySpend(hero, action));
            Assert.That(action.Comp.ResolvedRank, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ASignatureSpellHeightensFreelyFromLevelThree()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            const string source = "class:Sorcerer:Signature Spells";
            var picks = new List<CFSpellPick> { Pick(1, 0, "BreatheFire"), Pick(1, 1, "Sleep"), Pick(2, 0, "Blur") };
            var build = new CFCharacterBuildData { Class = "Sorcerer", Spells = picks };
            build.OptionPicks.Add(new CFOptionPick { Source = source, Slot = 0, Value = CFOptionChoices.SignaturePrefix + "BreatheFire" });
            build.OptionPicks.Add(new CFOptionPick { Source = source, Slot = 1, Value = CFOptionChoices.SignaturePrefix + "Fireball" });

            var hero = SEntMan.SpawnAttachedTo("CFSpellSlotHero", _map.Local(0, 0));
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));
            Assert.That(book.SignatureSpells, Is.Empty, "The feature comes at level 3.");

            LevelTo(hero, 3);
            Assert.Multiple(() =>
            {
                Assert.That(book.SignatureSpells.Select(s => s.Id), Is.EqualTo(new[] { "BreatheFire" }), "Fireball is not a spell it knows.");
                Assert.That(CFPreparedSpells.CastableRanks(book, "BreatheFire", 1), Is.EqualTo(new[] { 1, 2 }));
                Assert.That(CFPreparedSpells.CastableRanks(book, "Sleep", 1), Is.EqualTo(new[] { 1 }));
            });
        });
    }

    [Test]
    public async Task APlanCanHeightenButNotPutASpellBelowItsRank()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Caster("Wizard");
            LevelTo(hero, 3);
            var book = CFCastingEntries.EnsureMain(SEntMan.GetComponent<CFSpellbookComponent>(hero));
            var preparation = SEntMan.System<CFSpellPreparationSystem>();
            book.Repertoire.Add("Blur");

            Assert.That(preparation.TrySetPlan((hero, SEntMan.GetComponent<CFSpellbookComponent>(hero)), new List<CFPreparedSlot> { new("Sleep", 2) }));
            Assert.That(preparation.TrySetPlan((hero, SEntMan.GetComponent<CFSpellbookComponent>(hero)), new List<CFPreparedSlot> { new("Blur", 1) }), Is.False);
        });
    }

    [Test]
    public async Task ASpellAboveItsSlotIsLeftOut()
    {
        await Server.WaitAssertion(() =>
        {
            // A client could send a rank 3 spell in a rank 1 slot.
            var picks = new List<CFSpellPick> { Pick(1, 0, "Fireball"), Pick(1, 1, "Sleep") };
            var within = CFSpellSlots.Within(picks, new[] { 5, 2 }, Server.ProtoMan);
            Assert.That(within.Select(p => p.Spell.Id), Is.EquivalentTo(new[] { "Sleep" }));
        });
    }

    [Test]
    public async Task AClassThatDoesNotCastGetsNoSpellsFromItsPicks()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            // A client could send spell picks for a Barbarian, bonus spells included.
            var picks = Picks();
            picks.Add(Pick(0, 0, "ElectricArc"));
            picks.Add(Pick(CFSpellSlots.BonusRank, 0, "Fireball"));
            var hero = Caster("Barbarian", picks);

            Assert.Multiple(() =>
            {
                Assert.That(CFSpellSlots.ForClass(Server.ProtoMan.Index(new Robust.Shared.Prototypes.ProtoId<CFClassPrototype>("Barbarian"))), Is.Empty);
                Assert.That(SEntMan.HasComponent<CFSpellbookComponent>(hero), Is.False);
                Assert.That(Knows(hero, "CFSleep"), Is.False);
                Assert.That(Knows(hero, "CFElectricArc"), Is.False);
                Assert.That(Knows(hero, "CFFireball"), Is.False);
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(hero).SpellPicks, Is.Empty);
            });
        });
    }

    [Test]
    public async Task ASpellOfAnotherTraditionIsLeftOut()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            // Heal is divine and primal, Sleep arcane and occult.
            var wizard = Caster("Wizard", new List<CFSpellPick> { Pick(1, 0, "Heal"), Pick(1, 1, "Sleep") });
            Assert.Multiple(() =>
            {
                Assert.That(Knows(wizard, "CFHeal"), Is.False);
                Assert.That(Knows(wizard, "CFSleep"), Is.True);
                Assert.That(Book(wizard).PreparedSlots.Select(s => s.Spell.Id), Is.EqualTo(new[] { "Sleep" }));
            });

            // An angelic bloodline makes a Sorcerer divine, so the arcane and primal spells go.
            var build = new CFCharacterBuildData
            {
                Class = "Sorcerer",
                Spells = new List<CFSpellPick> { Pick(1, 0, "Heal"), Pick(1, 1, "Grease"), Pick(1, 2, "Bless") },
            };
            build.ClassChoices.Add("BloodlineAngelic");
            var allowed = CFSpellSlots.Allowed(Server.ProtoMan, build);
            Assert.That(allowed.Select(p => p.Spell.Id), Is.EquivalentTo(new[] { "Heal", "Bless" }));
        });
    }
}
