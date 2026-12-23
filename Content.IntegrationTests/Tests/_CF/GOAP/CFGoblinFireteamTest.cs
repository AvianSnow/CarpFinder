using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Tactics;
using Content.Shared.CCVar;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.CF.GOAP;

[TestFixture]
[TestOf(typeof(CFGOAPEncounterSystem))]
public sealed partial class CFGoblinFireteamTest : GameTest
{
    private sealed partial class CastListenerSystem : TestListenerSystem<CFSpellCastEvent>;
    private sealed partial class DamageListenerSystem : TestListenerSystem<CFDamagedEvent>;

    private static readonly Box2i Footprint = new(-2, -1, 6, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGoblinFireteamTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 1
    maxHp: 1000
    currentHp: 1000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFGOAPEncounterSystem Encounters => SEntMan.System<CFGOAPEncounterSystem>();

    private Entity<CFGOAPEncounterSpawnerComponent> SpawnPair(CFDevMap map)
    {
        var uid = SEntMan.SpawnAttachedTo("CFEncounterSpawnerGoblinFireteam", map.Local(0, 0));
        var spawner = new Entity<CFGOAPEncounterSpawnerComponent>(uid, SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(uid));
        Encounters.Spawn(spawner);
        Assert.That(spawner.Comp.Members.Select(m => SEntMan.GetComponent<MetaDataComponent>(m).EntityPrototype!.ID),
            Is.EqualTo(new[] { "CFGoblinCommando", "CFGoblinPyro" }));
        return spawner;
    }

    [Test]
    public async Task TheCommandoThreatensAtTenFeetWhileThePyroHasALegalSpell()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var group = SpawnPair(map);
            var commando = group.Comp.Members[0];
            var pyro = group.Comp.Members[1];
            // The ring puts the commando one tile east and the pyro one west of the marker.
            var hero = SEntMan.SpawnAttachedTo("CFGoblinFireteamTestHero", map.Local(3, 0));
            var polearm = SEntMan.System<SharedHandsSystem>().EnumerateHeld(commando)
                .First(item => SEntMan.HasComponent<CFWeaponComponent>(item));
            var reach = SEntMan.System<CFWeaponSystem>().ReachFeet(polearm);
            var sizes = SEntMan.System<CFSizeSystem>();
            Assert.That(reach, Is.EqualTo(10));
            Assert.That(sizes.InReach(commando, hero, reach));
            Assert.That(sizes.InReach(commando, hero, 5), Is.False);

            var goap = SEntMan.System<CFGOAPSystem>();
            foreach (var member in group.Comp.Members)
            {
                var brain = SEntMan.GetComponent<CFGOAPComponent>(member);
                goap.Think((member, brain));
                Assert.That(brain.Target, Is.EqualTo(hero));
                Assert.That(brain.Plan, Is.Not.Empty);
            }

            var choices = new List<CFGOAPCastChoice>();
            SEntMan.System<CFGOAPTacticsSystem>().CastChoices((pyro, SEntMan.GetComponent<CFGOAPComponent>(pyro)), choices);
            Assert.That(choices.Any(c => c.Target == hero && c.Value > 0
                && SEntMan.GetComponent<CFSpellComponent>(c.Spell).Spell.Id == "Ignition"));
            Assert.That(choices.Any(c => c.Target == commando
                && SEntMan.GetComponent<CFSpellComponent>(c.Spell).Spell.Id == "Ignition"), Is.False);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, map.Local(5, 0));
            Assert.That(sizes.InReach(commando, hero, reach), Is.False);
        });
    }

    [Test]
    public async Task ThePairFightsWithoutOrdersAndCanBeDefeatedAndRespawned()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var config = Server.ResolveDependency<IConfigurationManager>();
        var enabled = false;
        Entity<CFGOAPEncounterSpawnerComponent> group = default;
        EntityUid hero = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                enabled = config.GetCVar(CCVars.NPCEnabled);
                group = SpawnPair(map);
                hero = SEntMan.SpawnAttachedTo("CFGoblinFireteamTestHero", map.Local(3, 0));
                SEntMan.EnsureComponent<TestListenerComponent>(group.Comp.Members[1]);
                SEntMan.EnsureComponent<TestListenerComponent>(hero);
                var physics = SEntMan.System<SharedPhysicsSystem>();
                physics.WakeBody(hero);
                foreach (var member in group.Comp.Members)
                {
                    physics.WakeBody(member);
                    SEntMan.System<CFGOAPDriverSystem>().Wake(member);
                }
                config.SetCVar(CCVars.NPCEnabled, true);
            });

            await Pair.RunTicksSync(450);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp, Is.LessThan(1000));
                var first = group.Comp.Members.ToArray();
                Assert.That(first, Has.Length.EqualTo(2));
                // CFSpellCastEvent fires only after the caster has paid for a legal spell.
                var casts = SEntMan.System<CastListenerSystem>().GetEvents(first[1])
                    .Select(ev => SEntMan.GetComponent<CFSpellComponent>(ev.Spell).Spell.Id).ToArray();
                Assert.That(casts, Does.Contain("Ignition"));
                Assert.That(SEntMan.System<DamageListenerSystem>().Count(hero, ev => ev.Source == first[0] && ev.Amount > 0),
                    Is.Positive, "The commando dealt damage independently of the pyro.");

                foreach (var member in first)
                {
                    SEntMan.System<CFEffectSystem>().DealDamage(hero, member, 500, "Slashing", critical: false);
                    Assert.That(SEntMan.System<MobStateSystem>().IsAlive(member), Is.False);
                }

                Assert.That(group.Comp.Members, Is.Empty);
                Encounters.Spawn(group);
                Assert.That(group.Comp.Members, Has.Count.EqualTo(2));
                Assert.That(group.Comp.Members.Intersect(first), Is.Empty);
                Assert.That(group.Comp.Armed, Is.False);
                Assert.That(group.Comp.Routed, Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() => config.SetCVar(CCVars.NPCEnabled, enabled));
        }
    }
}
