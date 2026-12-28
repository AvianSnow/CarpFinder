using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Party;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// A kill's XP goes to the party members near it, worked out from their level, and shrinks for more than four of
/// them. Members far away neither gain nor count.
/// </summary>
[TestFixture]
[TestOf(typeof(CFExperienceSystem))]
public sealed class CFPartyXpTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFPartyXpTestHero
  components:
  - type: CFCombatant
    level: 1
  - type: CFAbilityScore
  - type: CFExperience
  - type: CFPlayerCharacter
  - type: SSDIndicator
    isSSD: false

- type: entity
  parent: CFPartyXpTestHero
  id: CFPartyXpTestSleeper
  components:
  - type: SSDIndicator
    isSSD: true
";

    private CFDevMap _map = default!;

    private CFExperienceSystem Experience => SEntMan.System<CFExperienceSystem>();

    private List<EntityUid> Party(string name, int size, int x = 1)
    {
        var party = SEntMan.System<CFPartySystem>();
        var members = new List<EntityUid>();
        for (var i = 0; i < size; i++)
        {
            var mob = SEntMan.SpawnAttachedTo("CFPartyXpTestHero", _map.Local(x, 0));
            party.Join(mob, name);
            members.Add(mob);
        }

        return members;
    }

    private int Xp(EntityUid mob) => SEntMan.GetComponent<CFExperienceComponent>(mob).Xp;

    [Test]
    public async Task FourShareInFullAndSixShareFourSixths()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var four = Party("XpTestFour", 4);
            Assert.That(Experience.AwardCreature(four[0], 1), Is.EqualTo(40));
            Assert.That(four.Select(Xp), Is.All.EqualTo(40), "Four is the baseline: everyone gets the whole 40.");

            var six = Party("XpTestSix", 6);
            Assert.That(Experience.AwardCreature(six[0], 1), Is.EqualTo(27));
            Assert.That(six.Select(Xp), Is.All.EqualTo(27), "Six get 4/6 of 40 each, rounded.");

            var alone = Party("XpTestAlone", 1);
            Assert.That(Experience.AwardCreature(alone[0], 1), Is.EqualTo(40), "Alone is no better than four.");

            var whole = CFExperienceAwards.QuestXp(CFQuestTier.Moderate, 0);
            var share = (int) System.Math.Round(whole * 4 / 6.0, System.MidpointRounding.AwayFromZero);
            Assert.That(Experience.AwardQuest(six[0], 1, CFQuestTier.Moderate), Is.EqualTo(share),
                "A quest's award is shared the same way: 4/6 of the whole.");
        });
    }

    [Test]
    public async Task MembersFarAwayNeitherGainNorCount()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var near = Party("XpTestSpread", 4);
            var far = Party("XpTestSpread", 2, x: 80);

            Assert.That(Experience.Recipients(near[0]), Has.Count.EqualTo(4),
                "The two 80 tiles away are past the 60 tile range.");
            Assert.That(Experience.AwardCreature(near[0], 1), Is.EqualTo(40),
                "Four near the kill is the baseline, whatever the party's whole size.");
            Assert.That(near.Select(Xp), Is.All.EqualTo(40));
            Assert.That(far.Select(Xp), Is.All.EqualTo(0));
        });
    }

    [Test]
    public async Task TheLevelIsTheNearPartysHighest()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var party = Party("XpTestLevels", 2);
            SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(party[1]).Level = 3;

            // A level 1 creature is 2 below the party's level 3: 20 XP. The level 1 character is behind and gets double.
            Assert.That(Experience.AwardCreature(party[0], 1), Is.EqualTo(20));
            Assert.That(Xp(party[1]), Is.EqualTo(20));
            Assert.That(Xp(party[0]), Is.EqualTo(40));
        });
    }

    /// <summary>
    /// Every Adventurer starts in one party, so the crew of an airship is what counts: for the size of what it meets and
    /// for who shares its XP, even with the rest of the server standing round the quest board.
    /// </summary>
    [Test]
    public async Task AnAirshipsCrewSharesAndSizesAloneInAJobsParty()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var all = Party("Adventurers", 12);
            var crew = all.Take(3).ToList();
            var others = all.Skip(3).ToList();
            SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(others[0]).Level = 5;
            SEntMan.GetComponent<Content.Shared.CF.Combat.CFCombatantComponent>(crew[1]).Level = 2;
            Experience.SignOn(crew);

            Assert.Multiple(() =>
            {
                Assert.That(Experience.Recipients(crew[0]), Is.EquivalentTo(crew));
                Assert.That(Experience.Recipients(others[0]), Is.EquivalentTo(others), "Nor do the crew dilute theirs.");
                Assert.That(Experience.Party(crew[0]), Is.EqualTo((2, 3)), "Built for the crew, at its highest level.");
            });
        });
    }

    /// <summary>The crew sizes encounters whatever party it is in; a party players made still shares as it did.</summary>
    [Test]
    public async Task ACrewSizesEncountersButAMadePartySharesAsBefore()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var made = Party("XpTestMade", 4);
            var loner = SEntMan.SpawnAttachedTo("CFPartyXpTestHero", _map.Local(1, 0));
            var sleeper = SEntMan.SpawnAttachedTo("CFPartyXpTestSleeper", _map.Local(1, 0));
            Experience.SignOn(new[] { made[0], loner, sleeper });

            Assert.Multiple(() =>
            {
                Assert.That(Experience.Party(made[0]).Size, Is.EqualTo(2), "Two awake aboard, whatever their parties.");
                Assert.That(Experience.Recipients(made[0]), Is.EquivalentTo(made));
                Assert.That(Experience.Party(made[1]).Size, Is.EqualTo(4), "One who has not flown counts its own party.");
            });
        });
    }
}
