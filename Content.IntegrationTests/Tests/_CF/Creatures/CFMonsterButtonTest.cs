using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Combat;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Combat;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Creatures;

/// <summary>A player in a monster's body chooses its Strikes and abilities with action buttons.</summary>
[TestFixture]
[TestOf(typeof(CFMonsterButtonSystem))]
public sealed class CFMonsterButtonTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, DummyTicker = false };

    private CFMonsterButtonSystem Buttons => SEntMan.System<CFMonsterButtonSystem>();
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();

    private List<Entity<ActionComponent>> Of(EntityUid mob, CFMonsterButton? button = null)
    {
        return Actions.GetActions(mob)
            .Where(action => SEntMan.TryGetComponent(action, out CFMonsterButtonComponent comp)
                             && (button == null || comp.Button == button))
            .ToList();
    }

    private Entity<ActionComponent> Named(EntityUid mob, string name)
    {
        return Of(mob).Single(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityName == name);
    }

    /// <summary>The features a player has something to choose in. A monster with one and no button for it fails.</summary>
    [Test]
    public async Task EveryMonsterHasAButtonForWhatItsPlayerChooses()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var failures = new List<string>();
            var monsters = 0;
            foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>().ToList())
            {
                if (proto.Abstract || proto.ID.Contains("Test") || !proto.ID.StartsWith("CF"))
                    continue;

                var strikes = proto.TryComp<CFMonsterAttacksComponent>(out var attacks, SEntMan.ComponentFactory)
                              && attacks.Attacks.Count > 1 ? attacks.Attacks.Count : 0;
                var expected = new List<CFMonsterButton>();
                void Has<T>(CFMonsterButton button) where T : IComponent, new()
                {
                    if (proto.HasComp<T>(SEntMan.ComponentFactory))
                        expected.Add(button);
                }

                Has<CFBeastTechniqueComponent>(CFMonsterButton.Technique);
                Has<CFHydraComponent>(CFMonsterButton.HydraStorm);
                Has<CFWerewolfComponent>(CFMonsterButton.ShapeWolf);
                Has<CFOrcBattleCryComponent>(CFMonsterButton.BattleCry);
                Has<CFFormationComponent>(CFMonsterButton.FormationAttack);
                Has<CFScamperComponent>(CFMonsterButton.Scamper);
                Has<CFHauntingComponent>(CFMonsterButton.Moan);
                if (strikes == 0 && expected.Count == 0)
                    continue;

                monsters++;
                var mob = SEntMan.SpawnAttachedTo(proto.ID, map.Local(0, 0));
                if (Of(mob).Count != 0)
                    failures.Add($"{proto.ID} has buttons with no player in it");

                Buttons.Give(mob);
                if (Of(mob, CFMonsterButton.Attack).Count != strikes)
                    failures.Add($"{proto.ID} has {Of(mob, CFMonsterButton.Attack).Count} buttons for {strikes} Strikes");
                if (strikes > 0 && Of(mob, CFMonsterButton.Attack).Count(action => action.Comp.Toggled) != 1)
                    failures.Add($"{proto.ID} should show one Strike as chosen");
                foreach (var button in expected.Where(button => Of(mob, button).Count != 1))
                    failures.Add($"{proto.ID} has no single button for {button}");

                Buttons.Take(mob);
                if (Of(mob).Count != 0)
                    failures.Add($"{proto.ID} keeps its buttons");
                SEntMan.DeleteEntity(mob);
            }

            Assert.That(monsters, Is.GreaterThan(15), "The monsters should all be found.");
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        });
    }

    [Test]
    public async Task APlayerPicksTheDragonsTailAndTheButtonsLeaveWithThem()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var session = Pair.Player!;
        EntityUid dragon = default;
        await Server.WaitPost(() => dragon = SEntMan.SpawnAttachedTo("CFMobJuvenileHornedDragon", map.Local(0, 0)));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            var role = SEntMan.GetComponent<GhostRoleComponent>(dragon).Identifier;
            Assert.That(SEntMan.System<GhostRoleSystem>().Takeover(session, role));
        });
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Of(dragon, CFMonsterButton.Attack)
                .Select(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityName),
                Is.EquivalentTo(new[] { "Jaws", "Claw", "Tail", "Horn" }));

            var tail = Named(dragon, "Tail");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(tail).EntityDescription, Does.Contain("10 feet"));
            Assert.That(tail.Comp.Toggled, Is.False);
            Actions.PerformAction(dragon, tail);
            var attacks = SEntMan.GetComponent<CFMonsterAttacksComponent>(dragon);
            Assert.That(attacks.Attacks[attacks.Current].Name, Is.EqualTo("tail"));
            Assert.That(tail.Comp.Toggled);
            Assert.That(Of(dragon, CFMonsterButton.Attack).Count(action => action.Comp.Toggled), Is.EqualTo(1));

            var frenzy = Named(dragon, "Draconic Frenzy");
            Actions.PerformAction(dragon, frenzy);
            Assert.That(SEntMan.GetComponent<CFBeastTechniqueComponent>(dragon).Prepared);
            Assert.That(frenzy.Comp.Toggled);
        });

        await Pair.RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            var names = CEntMan.System<SharedActionsSystem>().GetActions(Client.AttachedEntity!.Value)
                .Where(action => action.Comp.Toggled)
                .Select(action => CEntMan.GetComponent<MetaDataComponent>(action).EntityName);
            Assert.That(names, Is.EquivalentTo(new[] { "Tail", "Draconic Frenzy" }), "What the player sees lit.");
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, null));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Of(dragon), Is.Empty);
            Assert.That(SEntMan.HasComponent<CFMonsterButtonsComponent>(dragon), Is.False);
        });
    }

    [Test]
    public async Task ABiteThatNeedsAHoldIsGreyWithoutOne()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var zombie = SEntMan.SpawnAttachedTo("CFMobPlagueZombie", map.Local(0, 0));
            var prey = SEntMan.SpawnAttachedTo("MobHuman", map.Local(1, 0));
            Buttons.Give(zombie);
            var buttons = SEntMan.GetComponent<CFMonsterButtonsComponent>(zombie);
            var bite = Named(zombie, "Zombie Bite");
            var fist = Named(zombie, "Fist");
            Assert.That(bite.Comp.Enabled, Is.False);

            var held = SEntMan.EnsureComponent<CFConditionComponent>(prey);
            held.Grabbed = true;
            held.Grabber = zombie;
            Buttons.Refresh((zombie, buttons));
            Assert.That(bite.Comp.Enabled);
            Actions.PerformAction(zombie, bite);
            Assert.That(bite.Comp.Toggled);

            held.Grabbed = false;
            held.Grabber = null;
            Buttons.Refresh((zombie, buttons));
            Buttons.Refresh((zombie, buttons));
            Assert.That(bite.Comp.Enabled, Is.False);
            Assert.That(bite.Comp.Toggled, Is.False);
            Assert.That(fist.Comp.Toggled, "Without its prey the zombie goes back to its fist.");
        });
    }

    [Test]
    public async Task AWerewolfChangesShapeAndItsAttacksWithIt()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var wolf = SEntMan.SpawnAttachedTo("CFMobWerewolf", map.Local(0, 0));
            Buttons.Give(wolf);
            Assert.That(Named(wolf, "Wolf jaws").Comp.Enabled, Is.False);
            Actions.PerformAction(wolf, Named(wolf, "Wolf Shape"));
            Assert.That(SEntMan.GetComponent<CFWerewolfComponent>(wolf).Shape, Is.EqualTo(CFWerewolfShape.Wolf));
            Assert.That(Named(wolf, "Wolf jaws").Comp.Toggled);
            Assert.That(Named(wolf, "Claw").Comp.Enabled, Is.False);
        });
    }
}
