using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.GOAP;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
public sealed class CFFarmAnimalTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("CFMobFarmPig", 1, 13, 30, 40, 8)]
    [TestCase("CFMobFarmRam", 0, 14, 16, 35, 5)]
    [TestCase("CFMobHouseCat", -1, 15, 8, 25, 6)]
    public async Task FarmAnimalsSpawnNeutralWithPrintedStats(string id, int level, int ac, int hp, int speed, int attack)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(id, map.Local(0, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
            Assert.That(combat.Level, Is.EqualTo(level));
            Assert.That(combat.ArmorClass, Is.EqualTo(ac));
            Assert.That(combat.CurrentHp, Is.EqualTo(hp));
            Assert.That(combat.SpeedFeet, Is.EqualTo(speed));
            Assert.That(combat.PrintedAttack, Is.EqualTo(attack));
            Assert.That(SEntMan.GetComponent<CFFactionComponent>(mob).Faction == "Neutral");
            var brain = SEntMan.GetComponent<CFGOAPComponent>(mob);
            Assert.That(brain.KeepOwnLists);
            Assert.That(brain.Actions.Select(action => action.ToString()),
                Is.EquivalentTo(new[] { "PutOutFire", "GoHome", "Wander" }));
            Assert.That(SEntMan.HasComponent<GhostTakeoverAvailableComponent>(mob));
            var role = SEntMan.GetComponent<GhostRoleComponent>(mob);
            Assert.That(role.MindRoles.Contains("MindRoleGhostRoleFreeAgent"));
            Assert.That(role.MindRoles.Contains("MindRoleGhostRoleTeamAntagonist"), Is.False);

            switch (id)
            {
                case "CFMobFarmPig":
                    Assert.That(SEntMan.HasComponent<CFMonsterFerocityComponent>(mob));
                    break;
                case "CFMobFarmRam":
                    Assert.That(SEntMan.GetComponent<CFMonsterAttacksComponent>(mob).Attacks.Single().FollowUp,
                        Is.EqualTo(CFFollowUp.Push));
                    break;
                case "CFMobHouseCat":
                    Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(mob).ClimbFeet, Is.EqualTo(15));
                    Assert.That(SEntMan.GetComponent<CFMonsterAttacksComponent>(mob).Attacks, Has.Count.EqualTo(2));
                    break;
            }
        });
    }
}
