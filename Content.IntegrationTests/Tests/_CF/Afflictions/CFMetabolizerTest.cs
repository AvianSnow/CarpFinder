using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFMetabolizerTest : GameTest
{
    private const string Item = "CFContagionMetabolizerLesser";
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static CFActiveAffliction Case(string id) =>
        new() { Id = id, Stage = 1, NextTick = TimeSpan.FromDays(10) };

    [Test]
    public async Task DrinkingAnElixirCuresOnePoisonAndPreventsASecondDose()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid hero = default;
        EntityUid item = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var active = SEntMan.EnsureComponent<CFAfflictionsComponent>(hero).Active;
            active.Add(Case("ViperVenom"));
            active.Add(Case("GiantTarantulaVenom"));
            item = SEntMan.SpawnAttachedTo(Item, map.Local(0, 0));
            var elixir = SEntMan.GetComponent<CFContagionMetabolizerComponent>(item);
            Assert.That(elixir.Rank, Is.EqualTo(3));
            Assert.That(elixir.Modifier, Is.EqualTo(11));
            elixir.Modifier = 100;
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false));
            SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(hero, item, checkCanUse: false, checkCanInteract: false);
        });

        await Pair.RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(item));
            var system = SEntMan.System<CFAfflictionSystem>();
            Assert.That(system.Stage(hero, "GiantTarantulaVenom"), Is.Null);
            Assert.That(system.Stage(hero, "ViperVenom"), Is.EqualTo(1));
            var second = SEntMan.SpawnAttachedTo(Item, map.Local(0, 0));
            var elixir = SEntMan.GetComponent<CFContagionMetabolizerComponent>(second);
            elixir.Modifier = 100;
            system.Metabolize(hero, elixir);
            Assert.That(system.Stage(hero, "ViperVenom"), Is.EqualTo(1));
            SEntMan.GetComponent<CFMetabolizerDoseComponent>(hero).ImmuneUntil = TimeSpan.Zero;
            system.Metabolize(hero, elixir);
            Assert.That(system.Stage(hero, "ViperVenom"), Is.Null);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ADoseWaitsForItsOwnDisease(bool replace)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var active = SEntMan.EnsureComponent<CFAfflictionsComponent>(hero).Active;
            active.Add(Case("PutridPlague"));
            var bottle = SEntMan.SpawnAttachedTo(Item, map.Local(0, 0));
            var elixir = SEntMan.GetComponent<CFContagionMetabolizerComponent>(bottle);
            elixir.Modifier = 100;
            var system = SEntMan.System<CFAfflictionSystem>();
            system.Metabolize(hero, elixir);
            Assert.That(system.Has(hero, CFConditionKind.Diseased));
            var dose = SEntMan.GetComponent<CFMetabolizerDoseComponent>(hero);
            Assert.That(dose.Disease, Is.SameAs(active[0]));
            Assert.That(dose.Due, Is.LessThan(dose.ImmuneUntil));
            if (replace)
            {
                system.Cure(hero, CFConditionKind.Diseased);
                active.Add(Case("PutridPlague"));
            }
            dose.Due = TimeSpan.Zero;
        });

        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFMetabolizerDoseComponent>(hero).Disease, Is.Null);
            Assert.That(SEntMan.System<CFAfflictionSystem>().Has(hero, CFConditionKind.Diseased), Is.EqualTo(replace));
        });
    }

    [Test]
    public async Task QuickAlchemyNeedsLevelFiveAndUsesAHigherChirurgeonRank()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var combat = SEntMan.EnsureComponent<CFCombatantComponent>(hero);
            var quick = SEntMan.System<CFQuickAlchemySystem>();
            var action = SEntMan.SpawnAttachedTo("CFActQuickAlchemy", map.Local(1, 0));
            var modes = SEntMan.GetComponent<CFModeChoiceComponent>(action);
            modes.Chosen = 7;
            var option = modes.ChosenOption()!;
            combat.Level = 4;
            Assert.That(CFModeRequirements.Met(SEntMan, hero, option), Is.False);
            Assert.That(quick.Make(hero, Item, 6f, false), Is.Null);
            combat.Level = 5;
            Assert.That(CFModeRequirements.Met(SEntMan, hero, option));
            combat.Level = 9;
            SEntMan.EnsureComponent<CFCombatOptionsComponent>(hero).ChirurgeonField = true;
            SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
            var made = quick.Make(hero, Item, 6f, false);
            var elixir = SEntMan.GetComponent<CFContagionMetabolizerComponent>(made!.Value);
            Assert.That(elixir.Rank, Is.EqualTo(5));
            Assert.That(elixir.Modifier, Is.GreaterThanOrEqualTo(11));
        });
    }
}
