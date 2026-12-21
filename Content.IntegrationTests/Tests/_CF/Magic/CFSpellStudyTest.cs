using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Spells;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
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
