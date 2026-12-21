using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The dungeon core: breaking it gives its XP to the group around it.</summary>
[TestFixture]
[TestOf(typeof(CFDungeonCoreSystem))]
public sealed class CFDungeonCoreTest : GameTest
{
    private static readonly EntProtoId Core = "CFDungeonCore";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFDungeonCoreTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 20
    currentHp: 20
  - type: CFAbilityScore
  - type: CFExperience
  - type: CFHeroPoints
";

    /// <summary>Everyone on the core's map gains the XP the mapper set on it; someone on another map gains nothing.</summary>
    [Test]
    public async Task BreakingTheCoreGivesItsXpToTheGroupThere()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 4, 2), avoidStructures: true);

        EntityUid first = default;
        EntityUid second = default;
        EntityUid elsewhere = default;
        EntityUid core = default;

        await Server.WaitPost(() =>
        {
            first = SEntMan.SpawnAttachedTo("CFDungeonCoreTestHero", map.Local(0, 0));
            second = SEntMan.SpawnAttachedTo("CFDungeonCoreTestHero", map.Local(1, 0));

            SEntMan.System<SharedMapSystem>().CreateMap(out var other);
            elsewhere = SEntMan.Spawn("CFDungeonCoreTestHero", new MapCoordinates(0, 0, other));

            core = SEntMan.SpawnAttachedTo("CFDungeonCore", map.Local(3, 0));

            // What a mapper does with VV before saving a player-made adventure.
            SEntMan.GetComponent<CFDungeonCoreComponent>(core).Xp = 37;
        });

        await Server.WaitPost(() => SEntMan.System<CFObjectBreakSystem>().Break(null, core));
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(core), "The core broke.");
                Assert.That(SEntMan.GetComponent<CFHeroPointsComponent>(first).Points, Is.EqualTo(2));
                Assert.That(SEntMan.GetComponent<CFHeroPointsComponent>(second).Points, Is.EqualTo(2));
                Assert.That(SEntMan.GetComponent<CFHeroPointsComponent>(elsewhere).Points, Is.EqualTo(1));
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(first).Xp, Is.EqualTo(37));
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(second).Xp, Is.EqualTo(37),
                    "Everyone there shares it.");
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(elsewhere).Xp, Is.Zero,
                    "Nobody elsewhere gains it.");
            });
        });
    }

    /// <summary>Strikes wear the core down: it has the dungeon core material's Hit Points and Hardness.</summary>
    [Test]
    public async Task TheCoreIsMadeOfDungeonCoreCrystal()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index(Core);
            Assert.That(proto.TryComp(out CFMaterialComponent material, SEntMan.ComponentFactory));
            Assert.That(material!.Material.Id, Is.EqualTo("DungeonCore"));
            Assert.That(proto.TryComp(out CFDungeonCoreComponent coreComp, SEntMan.ComponentFactory));
            Assert.That(coreComp!.Xp, Is.EqualTo(80), "By default a core is a major accomplishment.");
        });
    }
}
