using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.ZLevels.Core.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Creatures;

[TestFixture]
public sealed class CFMonsterPerformanceTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);
    public override PoolSettings PoolSettings => new() { Connected = false };

    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();

    private Entity<ActionComponent> Action(EntityUid caster, string id)
        => Actions.GetActions(caster).Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id);

    [TestCase(" !msg secret ", true, "secret")]
    [TestCase(">  !MSG\tsecret", true, "secret")]
    [TestCase("!msg", true, "")]
    [TestCase("!msgboard", false, "")]
    [TestCase("ordinary speech", false, "")]
    public void PrivatePrefixIsRecognizedBeforeDeadOrLocalChat(string line, bool reserved, string expected)
    {
        Assert.That(CFMessageSystem.TryReadLine(line, out var text), Is.EqualTo(reserved));
        Assert.That(text, Is.EqualTo(expected));
    }

    [Test]
    public async Task OneSongChecksTheChosenFoeAndOneOther()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(0, 0));
            var chosen = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(3, 0));
            var nearest = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(1, 0));
            var other = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(2, 0));
            foreach (var foe in new[] { chosen, nearest, other })
                SEntMan.GetComponent<CFCombatantComponent>(foe).PrintedWill = -50;

            Actions.PerformAction(caster, Action(caster, "CFActGoblinWarSong"), new CFActivityTargetEvent { Target = chosen });
            var bonuses = SEntMan.System<CFBonusSystem>();
            Assert.That(bonuses.Total(chosen, CFBonusStat.Will), Is.EqualTo(-1));
            Assert.That(bonuses.Total(nearest, CFBonusStat.Perception), Is.EqualTo(-1));
            Assert.That(bonuses.Total(other, CFBonusStat.Will), Is.Zero);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(caster).Stamina, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task DisplayRequiresCastingAndAutomaticallyInspiresAnotherKoboldOnce()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mage = SEntMan.SpawnAttachedTo("CFKoboldCavernMage", map.Local(0, 0));
            var goblin = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(1, 0));
            var ally = SEntMan.SpawnAttachedTo("CFKoboldWarrior", map.Local(2, 0));
            var display = Action(mage, "CFActInspiringDisplay");
            var hp = SEntMan.GetComponent<CFCombatantComponent>(ally);
            Actions.PerformAction(mage, display, new CFActivityTargetEvent { Target = ally });
            Assert.That(hp.TemporaryHp, Is.Zero);

            Actions.PerformAction(mage, Action(mage, "CFDetectMagic"), new CFSpellCastInstantEvent());
            Assert.That(hp.TemporaryHp, Is.EqualTo(4));
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(goblin).TemporaryHp, Is.Zero);
            Assert.That(SEntMan.GetComponent<CFCavernMageComponent>(mage).DisplayUntil, Is.EqualTo(System.TimeSpan.Zero));
        });
    }

    [Test]
    public async Task InterveningActionClosesDisplayWindow()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mage = SEntMan.SpawnAttachedTo("CFKoboldCavernMage", map.Local(0, 0));
            Actions.PerformAction(mage, Action(mage, "CFDetectMagic"), new CFSpellCastInstantEvent());
            var state = SEntMan.GetComponent<CFCavernMageComponent>(mage);
            Assert.That(state.DisplayUntil, Is.GreaterThan(System.TimeSpan.Zero));
            Assert.That(SEntMan.System<CFActionPoolSystem>().TrySpendActions(mage, 1));
            Assert.That(state.DisplayUntil, Is.EqualTo(System.TimeSpan.Zero));
        });
    }

    [Test]
    public async Task MessageAllowsOneReactionReplyAndRejectsExpiry()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(0, 0));
            var ally = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var messages = SEntMan.System<CFMessageSystem>();
            Actions.PerformAction(caster, Action(caster, "CFMessage"), new CFSpellCastTargetEvent { Target = ally });
            Assert.That(messages.TrySend(caster, out var heardBy));
            Assert.That(heardBy, Is.EqualTo(ally));
            Assert.That(messages.TrySend(caster, out _), Is.False);
            Assert.That(messages.TrySend(ally, out var answer));
            Assert.That(answer, Is.EqualTo(caster));
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(ally).ReactionSpent, Is.Not.Zero);
            Assert.That(messages.TrySend(ally, out _), Is.False);

            messages.Begin(caster, ally);
            SEntMan.GetComponent<CFMessageLinkComponent>(caster).Expires = System.TimeSpan.Zero;
            Assert.That(messages.TrySend(caster, out _), Is.False);
        });
    }

    [Test]
    public async Task IncomingMessageDoesNotRedirectAnExistingReply()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var first = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(0, 0));
            var second = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(1, 0));
            var recipient = SEntMan.SpawnAttachedTo("CFGoblinCommando", map.Local(2, 0));
            var messages = SEntMan.System<CFMessageSystem>();
            messages.Begin(first, recipient);
            Assert.That(messages.TrySend(first, out _));
            messages.Begin(second, recipient);
            Assert.That(messages.TrySend(second, out _));
            Assert.That(messages.TrySend(recipient, out var answer));
            Assert.That(answer, Is.EqualTo(first));
        });
    }

    [Test]
    public async Task HandSuspendsOneItemAndRestoresGravityAfterSustainEnds()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid item = default;
        await Server.WaitAssertion(() =>
        {
            var caster = SEntMan.SpawnAttachedTo("CFGoblinPyro", map.Local(0, 0));
            var other = SEntMan.SpawnAttachedTo("CFGoblinWarChanter", map.Local(2, 0));
            item = SEntMan.SpawnAttachedTo("CFHealingPotionMinor", map.Local(1, 0));
            SEntMan.EnsureComponent<Content.Shared.CF.Items.CFBulkComponent>(item).Bulk = 0.1f;
            Actions.PerformAction(caster, Action(caster, "CFTelekineticHand"), new CFSpellCastTargetEvent { Target = item });
            var body = SEntMan.GetComponent<CFZPhysicsComponent>(item);
            Assert.That(body.LocalPosition, Is.GreaterThan(0f));
            Assert.That(body.GravityMultiplier, Is.Zero);
            Assert.That(SEntMan.System<CFTelekineticHandSystem>().CanLift(other, item), Is.False);
            var active = SEntMan.GetComponent<CFSustainedCastsComponent>(caster).Casts.Single();
            SEntMan.System<CFSpellSystem>().EndSustained(caster, active);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CFHandSuspensionComponent>(item), Is.False);
            Assert.That(SEntMan.GetComponent<CFZPhysicsComponent>(item).GravityMultiplier, Is.EqualTo(1f));
        });
    }
}
