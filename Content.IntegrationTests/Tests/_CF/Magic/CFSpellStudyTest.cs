using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.Shop;
using Content.Server.CF.Spells;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Spells;
using Robust.Shared.Prototypes;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Languages;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Magic;

[TestFixture]
[TestOf(typeof(CFSpellStudySystem))]
public sealed class CFSpellStudyTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFStudyTestReader
  components:
  - type: CFCombatant
    level: 3
  - type: CFAbilityScore
";

    private CFDevMap _map = default!;
    private CFSpellStudySystem Study => SEntMan.System<CFSpellStudySystem>();

    private EntityUid Reader()
    {
        var user = SEntMan.SpawnAttachedTo("CFStudyTestReader", _map.Local(1, 0));
        SEntMan.EnsureComponent<CFLanguagesComponent>(user).Known.Add("Common");
        var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(user);
        abilities.AbilityModifiers[CFAbility.Intelligence] = 100;
        abilities.AbilityModifiers[CFAbility.Wisdom] = 100;
        return user;
    }

    private EntityUid Give(EntityUid user, string id)
    {
        var item = SEntMan.SpawnAttachedTo(id, _map.Local(1, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, item));
        return item;
    }

    private CFCoinSystem Coins => SEntMan.System<CFCoinSystem>();

    private CFCastingEntry Caster(EntityUid user, bool prepared = true)
    {
        SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Arcana");
        var books = SEntMan.System<CFSpellbookSystem>();
        var book = books.AddEntry(user, "study", CFSpellTradition.Arcane, CFAbility.Intelligence, prepared);
        books.SetSlots(user, book.Id, new List<int> { 1 });
        return book;
    }

    [TestCase("Arcana")]
    [TestCase("Nature")]
    [TestCase("Religion")]
    [TestCase("Occultism")]
    [TestCase("Athletics")]
    public async Task MagicalShorthandRequiresExpertiseInOneMagicalSkill(string skill)
    {
        await Server.WaitAssertion(() =>
        {
            var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFMagicalShorthand"));
            var build = new CFCharacterBuildData { Class = "Wizard" };
            build.ClassTrainedSkills.Add(skill);
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, null, feat, 2), Is.False);
            build.SkillIncreaseLevel3 = skill;
            Assert.That(CFSkills.Qualifies(Server.ProtoMan, build, null, feat, 3), Is.EqualTo(skill != "Athletics"));
        });
    }

    private EntityUid Prodigy()
    {
        var user = Reader();
        Caster(user);
        var feat = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFSpellbookProdigy"));
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, feat);
        Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(user).MagicalShorthand);
        return user;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SpellbookProdigyGrantsShorthandAndNeverLosesCoinsOnFailure(bool success)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = Prodigy();
            if (!success)
                SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Intelligence] = -100;
            Give(user, "CFWallet");
            Coins.Pay(user, 100);
            var page = Give(user, "CFSpellPageFear");
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            Assert.That(Study.StartLearning(user, page, "study"));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<CFSpellbookComponent>(user).Entries[0];
            Assert.That(book.Repertoire.Contains("Fear"), Is.EqualTo(success));
            Assert.That(Coins.Total(user), Is.EqualTo(success ? 0 : 100));
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).Worked, Is.False);
        });
    }

    [Test]
    public async Task CopyingASpellUsesTheOneDailyJobAndCannotPayOutInCoins()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, page = default;
        await Server.WaitAssertion(() =>
        {
            user = Prodigy();
            page = Give(user, "CFSpellPageFear");
            SEntMan.GetComponent<CFCombatantComponent>(user).Level = 9;
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            var actions = SEntMan.EnsureComponent<CFSkillActionsComponent>(user);
            actions.Worked = true;
            Assert.That(Study.StartScribing(user, page, "study"), Is.False);
            actions.Worked = false;
            Assert.That(Study.StartLearning(user, page, "study"), Is.False);
            Assert.That(Study.StartScribing(user, page, "study"));
            Assert.That(actions.Worked, Is.False);
        });
        await RunSeconds(13);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFSkillActionsComponent>(user).Worked);
            Assert.That(Coins.Total(user), Is.Zero);
            Assert.That(Study.StartScribing(user, page, "study"), Is.False);
            Assert.That(Study.StartLearning(user, page, "study", 100), Is.False);
            Assert.That(Study.StartLearning(user, page, "study", 0));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFSpellbookComponent>(user).Entries[0].Repertoire.Contains("Fear"));
            Assert.That(Coins.Total(user), Is.Zero);
        });
    }

    [Test]
    public async Task StudyNeedsReadingTheRightTraditionFundsAndAnEligibleBook()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, page = default;
        await Server.WaitAssertion(() =>
        {
            user = Reader();
            var book = Caster(user);
            page = Give(user, "CFSpellPageFear");
            Give(user, "CFWallet");
            Coins.Pay(user, 200);
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            Assert.That(Coins.TrySpend(user, 200));
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
            Coins.Pay(user, 200);
            Assert.That(Study.StartLearning(user, page, "other"), Is.False);
            book.Tradition = CFSpellTradition.Primal;
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Nature");
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
            book.Tradition = CFSpellTradition.Divine;
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
            book.Tradition = CFSpellTradition.Arcane;
            Assert.That(Study.StartLearning(user, page, book.Id));
            Assert.That(Coins.Total(user), Is.EqualTo(200));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<CFSpellbookComponent>(user).Entries[0];
            Assert.That(book.Repertoire.Contains("Fear"));
            Assert.That(book.PreparedSlots, Is.Empty);
            Assert.That(CFPreparedSpells.CanCast(book, "Fear", 1), Is.False);
            Assert.That(CFPreparedSpells.IsValidPlan(book, new List<CFPreparedSlot> { new("Fear", 1) }));
            Assert.That(Coins.Total(user), Is.AnyOf(0, 100));
            Coins.Pay(user, 200);
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
        });
    }

    [Test]
    public async Task ASecondTraditionUsesOnlyItsOwnSkillAndSpellbook()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = Reader();
            Caster(user, prepared: false);
            var books = SEntMan.System<CFSpellbookSystem>();
            books.AddEntry(user, "second", CFSpellTradition.Divine, CFAbility.Wisdom, prepared: true);
            books.SetSlots(user, "second", new List<int> { 1 });
            var page = Give(user, "CFSpellPageFear");
            Give(user, "CFWallet");
            Coins.Pay(user, 200);
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            Assert.That(Study.StartLearning(user, page, "second"), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Religion");
            Assert.That(Study.StartLearning(user, page, "study"), Is.False);
            Assert.That(Study.StartLearning(user, page, "second"));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<CFSpellbookComponent>(user);
            Assert.That(book.Entries[0].Repertoire, Is.Empty);
            Assert.That(book.Entries[0].KnownAtRank, Is.Empty);
            Assert.That(book.Entries[1].Repertoire.Contains("Fear"));
            var plan = new List<CFPreparedSlot> { new("Fear", 1) };
            var system = SEntMan.System<CFSpellPreparationSystem>();
            Assert.That(system.TrySetPlan((user, book), plan, "study"), Is.False);
            Assert.That(system.TrySetPlan((user, book), plan, "second"));
            Assert.That(book.Entries[0].PlannedSlots, Is.Empty);
            Assert.That(book.Entries[1].PlannedSlots, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task FailedStudyBlocksAnotherCopyUntilLevelUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, page = default;
        await Server.WaitAssertion(() =>
        {
            user = Reader();
            var book = Caster(user);
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Intelligence] = -100;
            Give(user, "CFWallet");
            Coins.Pay(user, 600);
            page = Give(user, "CFSpellPageFear");
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            Assert.That(Study.StartLearning(user, page, book.Id));
        });
        await RunSeconds(16);
        await Server.WaitPost(() => SEntMan.DeleteEntity(page));
        await Server.WaitAssertion(() =>
        {
            var copy = Give(user, "CFSpellPageFear");
            SEntMan.GetComponent<CFSpellWritingComponent>(copy).Readers.Add(user);
            Assert.That(Coins.Total(user), Is.AnyOf(500, 600));
            Assert.That(SEntMan.GetComponent<CFSpellbookComponent>(user).Entries[0].Repertoire, Is.Empty);
            Assert.That(Study.StartLearning(user, copy, "study"), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(user).Level++;
            Assert.That(Study.StartLearning(user, copy, "study"));
            Assert.That(Coins.TrySpend(user, Coins.Total(user)));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFSpellbookComponent>(user).Entries[0].Repertoire, Is.Empty);
            Coins.Pay(user, 200);
            Assert.That(SEntMan.GetComponent<CFSpellStudyComponent>(user).FailedAt["Fear"], Is.EqualTo(3));
        });
    }

    [TestCase(true, "CFSpellPageFireball")]
    [TestCase(false, "CFSpellPageFear")]
    public async Task StudyNeverCreatesHigherRankSlotsOrExtraSpontaneousSpells(bool prepared, string pageId)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Reader();
            var book = Caster(user, prepared);
            Give(user, "CFWallet");
            Coins.Pay(user, 2000);
            var page = Give(user, pageId);
            SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers.Add(user);
            Assert.That(Study.StartLearning(user, page, book.Id), Is.False);
            Assert.That(Coins.Total(user), Is.EqualTo(2000));
            Assert.That(book.KnownAtRank, Is.Empty);
        });
    }

    [Test]
    public async Task StudentOfTheCanonAdjustsOnlyReligionAndNeverStacksImprovements()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Reader();
            var sacred = SEntMan.GetComponent<CFSpellWritingComponent>(Give(user, "CFSpellPageHeal"));
            var ordinary = SEntMan.GetComponent<CFSpellWritingComponent>(Give(user, "CFSpellPageFear"));
            var xp = SEntMan.EnsureComponent<CFExperienceComponent>(user);
            var build = new CFCharacterBuildData { Class = "Cleric", Deity = "Solhara" };
            xp.Build = build;
            var features = SEntMan.System<CFCharacterFeatureSystem>();
            var feat = Server.ProtoMan.Index<CFFeatPrototype>("CFStudentOfTheCanon");
            Assert.That(Study.CanonResult(user, sacred, "Religion", CFDegree.Failure, true), Is.EqualTo(CFDegree.Failure));
            features.ApplyFeat(user, feat);
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(user).StudentOfTheCanon, Is.True);

            foreach (var degree in new[] { CFDegree.CriticalFailure, CFDegree.Failure, CFDegree.Success, CFDegree.CriticalSuccess })
            {
                build.Deity = "Solhara";
                Assert.That(Study.CanonResult(user, sacred, "Religion", degree, true), Is.EqualTo(CFDegrees.Improve(degree)));
                var protectedDegree = degree == CFDegree.CriticalFailure ? CFDegree.Failure : degree;
                Assert.That(Study.CanonResult(user, sacred, "Religion", degree, false), Is.EqualTo(protectedDegree));
                Assert.That(Study.CanonResult(user, sacred, "Nature", degree, false), Is.EqualTo(degree));
                Assert.That(Study.CanonResult(user, ordinary, "Religion", degree, false), Is.EqualTo(degree));
                build.Deity = "Keth";
                Assert.That(Study.CanonResult(user, sacred, "Religion", degree, true), Is.EqualTo(protectedDegree));
                build.Deity = null;
                Assert.That(Study.CanonResult(user, sacred, "Religion", degree, true), Is.EqualTo(protectedDegree));
            }

            Assert.That(features.ReplaceFeat(user, feat, Server.ProtoMan.Index<CFFeatPrototype>("CFQuickDisguise")), Is.True);
            Assert.That(Study.CanonResult(user, sacred, "Religion", CFDegree.CriticalFailure, false),
                Is.EqualTo(CFDegree.CriticalFailure));
        });
    }

    [Test]
    public async Task RecallingTenetsIsPrivateToEachReaderAndIndependentOfDeciphering()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Reader();
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            var pool = SEntMan.GetComponent<CFActionPoolComponent>(user);
            var before = pool.Stamina;
            var page = Give(user, "CFSpellPageHeal");
            var other = Reader();
            Assert.That(Study.RecallFaith(other, page), Is.Null);
            Assert.That(Study.RecallFaith(user, Give(user, "CFSpellPageFear")), Is.Null);
            var languages = SEntMan.GetComponent<CFLanguagesComponent>(user);
            languages.Known.Clear();
            Assert.That(Study.RecallFaith(user, page), Is.Null);
            languages.Known.Add("Common");
            Assert.That(pool.Stamina, Is.EqualTo(before));
            SEntMan.EnsureComponent<CFExperienceComponent>(user).Build =
                new CFCharacterBuildData { Class = "Cleric", Deity = "Solhara" };
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFStudentOfTheCanon"));
            Assert.That(Study.RecallFaith(user, page), Is.EqualTo(CFDegree.CriticalSuccess));
            Assert.That(Study.RecallFaith(user, page), Is.Null);
            Assert.That(pool.Stamina, Is.EqualTo(before - pool.StaminaPerAction).Within(0.01));
            Assert.That(SEntMan.System<CFConditionSystem>().CanRecall(other, page), Is.True);
            Assert.That(SEntMan.GetComponent<CFSpellWritingComponent>(page).Readers, Is.Empty);
        });
    }

    [Test]
    public async Task FailedSacredReadingWithStudentOfTheCanonNeverGivesFalseText()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, page = default;
        await Server.WaitAssertion(() =>
        {
            user = Reader();
            SEntMan.GetComponent<CFCombatantComponent>(user).TrainedSkills.Add("Religion");
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Wisdom] = -100;
            SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index<CFFeatPrototype>("CFStudentOfTheCanon"));
            page = Give(user, "CFSpellPageHeal");
            Assert.That(Study.StartReading(user, page), Is.True);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var writing = SEntMan.GetComponent<CFSpellWritingComponent>(page);
            Assert.That(writing.Failed.Contains(user), Is.True);
            Assert.That(writing.Readers.Contains(user), Is.False);
        });
    }

    [Test]
    public async Task ReadingNeedsTheLanguageARelevantSkillAndThePageInHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, page = default;
        await Server.WaitAssertion(() =>
        {
            user = Reader();
            page = Give(user, "CFSpellPageHeal");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.TrainedSkills.Add("Arcana");
            Assert.That(Study.StartReading(user, page), Is.False);
            combat.TrainedSkills.Add("Nature");
            var languages = SEntMan.GetComponent<CFLanguagesComponent>(user);
            languages.Known.Clear();
            languages.Known.Add("Draconic");
            Assert.That(Study.StartReading(user, page), Is.False);
            languages.Known.Add("Common");
            Assert.That(Study.StartReading(user, page));
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var writing = SEntMan.GetComponent<CFSpellWritingComponent>(page);
            Assert.That(writing.Readers.Contains(user));
            Assert.That(Study.StartReading(user, page));
            var other = Reader();
            SEntMan.GetComponent<CFCombatantComponent>(other).TrainedSkills.Add("Nature");
            Assert.That(writing.Readers.Contains(other), Is.False);
            Assert.That(Study.StartReading(other, page), Is.False);
        });
    }
}
