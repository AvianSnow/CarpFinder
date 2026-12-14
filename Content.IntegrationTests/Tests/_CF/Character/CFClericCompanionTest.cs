using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Companions;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The cleric companion is a real Cleric build: it binds to the player beside it, levels with its master by the same
/// level up a player takes, with every pick filled, and every companion kind keeps its master's level.
/// </summary>
[TestFixture]
public sealed class CFClericCompanionTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFClericTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 30
    currentHp: 30
  - type: CFAbilityScore
  - type: CFPlayerCharacter
  - type: CFFaction
    faction: Neutral
";

    private CFDevMap _map = default!;

    private static int Level(IEntityManager entities, EntityUid uid)
    {
        return entities.GetComponent<CFCombatantComponent>(uid).Level;
    }

    private bool HasSpell(EntityUid uid, string action)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(uid)
            .Any(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action);
    }

    [Test]
    public async Task TheClericLevelsWithItsMaster()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFClericTestHero", _map.Local(0, 0));
            var cleric = SEntMan.SpawnAttachedTo("CFCompanionCleric", _map.Local(1, 0));

            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(cleric).Summoner, Is.EqualTo(master), "It follows the player beside it.");
            Assert.That(Level(SEntMan, cleric), Is.EqualTo(1));
            Assert.That(HasSpell(cleric, "CFHeal"), "Heal, from its divine font.");
            Assert.That(HasSpell(cleric, "CFBless"));
            Assert.That(HasSpell(cleric, "CFStabilize"));
            var hpAtOne = SEntMan.GetComponent<CFCombatantComponent>(cleric).MaxHp;

            var masterCombat = SEntMan.GetComponent<CFCombatantComponent>(master);
            masterCombat.Level = 5;
            SEntMan.System<CFCompanionSystem>().MatchOwnerLevel(master, masterCombat);

            Assert.That(Level(SEntMan, cleric), Is.EqualTo(5), "It takes every level its master has.");
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(cleric).MaxHp, Is.GreaterThan(hpAtOne));
            var slots = CFCastingEntries.Main(SEntMan.GetComponent<CFSpellbookComponent>(cleric))!.Slots;
            Assert.That(slots.Count, Is.GreaterThanOrEqualTo(4), "Rank 3 slots at level 5.");
        });
    }

    [Test]
    public async Task TheClericLeavesNoPickOpen()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var cleric = SEntMan.SpawnAttachedTo("CFCompanionCleric", _map.Local(1, 0));
            var modifiers = SEntMan.GetComponent<CFAbilityScoreComponent>(cleric).AbilityModifiers;
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var hero = prototypes.Index(new ProtoId<CFPremadeHeroPrototype>("CompanionCleric"));
            for (var level = 2; level <= 5; level++)
            {
                var build = hero.Build.Clone();
                build.Level = level;
                Assert.That(CFLevelUp.UnfilledSlots(prototypes, build, "Human", level, modifiers), Is.Empty, $"Level {level}");
            }
        });
    }

    [Test]
    public async Task TheClericIsNotOfferedToPlayers()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            Assert.That(CFPremadeHeroes.All(prototypes).Select(h => h.ID), Does.Not.Contain("CompanionCleric"));
        });
    }

    [Test]
    public async Task EveryCompanionKindMatchesItsMaster()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFClericTestHero", _map.Local(0, 0));
            var companions = SEntMan.System<CFCompanionSystem>();
            var pets = new Dictionary<string, EntityUid>();
            foreach (var (pet, body) in new[] { ("CFPetAntelope", "CFCompanionAntelope"), ("CFFamiliarCat", "CFFamiliarBodyCat"), ("CFPetConstruct", "CFCompanionConstruct") })
            {
                var uid = SEntMan.SpawnAttachedTo(body, _map.Local(1, 0));
                companions.Bind(master, uid);
                SEntMan.GetComponent<CFCompanionComponent>(uid).PetId = pet;
                pets[pet] = uid;
            }

            var masterCombat = SEntMan.GetComponent<CFCombatantComponent>(master);
            masterCombat.Level = 3;
            companions.MatchOwnerLevel(master, masterCombat);
            foreach (var (pet, uid) in pets)
            {
                Assert.That(Level(SEntMan, uid), Is.EqualTo(3), pet);
            }
        });
    }
}
