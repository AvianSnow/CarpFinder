#nullable enable

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Server.CF.Items;
using Content.Server.CF.Shop;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Shared.Chat;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>Adapted from Payton82341's activation and whisper test in CarpFinder PR #7.</summary>
[TestFixture]
public sealed partial class CFStoneOfEncouragementTest : GameTest
{
    private const string StoneId = "CFStoneOfEncouragement";
    private const string ActionId = "CFActStoneOfEncouragement";
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private sealed partial class SpeechListenerSystem : EntitySystem
    {
        public EntityUid Source;
        public EntitySpokeEvent? Heard;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        }

        private void OnSpoke(EntitySpokeEvent args)
        {
            if (args.Source == Source)
                Heard = args;
        }
    }

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFStoneOfEncouragementTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
";

    [Test]
    public async Task EncouragementExpiresAndTheStoneKeepsItsCooldownWhenPassedOn()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedMapSystem>().SetPaused(map.MapId, false);
            hero = SEntMan.SpawnAttachedTo("CFStoneOfEncouragementTestHero", map.Local(0, 0));
            var other = SEntMan.SpawnAttachedTo("CFStoneOfEncouragementTestHero", map.Local(1, 0));
            var stone = SEntMan.SpawnAttachedTo(StoneId, map.Local(0, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            var actions = SEntMan.System<SharedActionsSystem>();
            var timing = Server.ResolveDependency<IGameTiming>();
            Assert.That(hands.TryPickupAnyHand(hero, stone, checkActionBlocker: false));
            var action = actions.GetActions(hero).Single(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == ActionId);
            var attempt = new ActionAttemptEvent(hero, null);
            SEntMan.EventBus.RaiseLocalEvent(action, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);
            actions.PerformAction(hero, action);

            var bonuses = SEntMan.System<CFBonusSystem>();
            foreach (var stat in new[] { CFBonusStat.ArmorClass, CFBonusStat.AttackRoll, CFBonusStat.Damage,
                         CFBonusStat.Saves, CFBonusStat.Perception, CFBonusStat.SkillChecks })
            {
                Assert.That(bonuses.TotalOfType(hero, stat, CFBonusType.Status), Is.EqualTo(1), stat.ToString());
            }

            Assert.That(bonuses.Total(hero, CFBonusStat.WeaponDice), Is.Zero);
            Assert.That(bonuses.Total(hero, CFBonusStat.Speed), Is.Zero);
            Assert.That(action.Comp.Cooldown?.End, Is.EqualTo(timing.CurTime + TimeSpan.FromMinutes(5)));
            Assert.That(hands.TryDrop(hero, stone));
            Assert.That(actions.GetActions(hero).Any(a => a.Owner == action.Owner), Is.False);
            Assert.That(hands.TryPickupAnyHand(other, stone, checkActionBlocker: false));
            Assert.That(actions.GetActions(other).Any(a => a.Owner == action.Owner));
            Assert.That(actions.IsCooldownActive(action.Comp));
            Assert.That(bonuses.Total(other, CFBonusStat.AttackRoll), Is.Zero);
        });

        await Pair.RunTicksSync(7 * Server.ResolveDependency<IGameTiming>().TickRate);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFBonusSystem>().Total(hero, CFBonusStat.AttackRoll), Is.Zero));
    }

    [Test]
    public async Task TheStoneWhispersOnlyWhileHeld()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedMapSystem>().SetPaused(map.MapId, false);
            var stone = SEntMan.SpawnAttachedTo(StoneId, map.Local(0, 0));
            var hero = SEntMan.SpawnAttachedTo("CFStoneOfEncouragementTestHero", map.Local(0, 0));
            var timing = Server.ResolveDependency<IGameTiming>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var speaker = SEntMan.GetComponent<CFStoneOfEncouragementComponent>(stone);
            var system = SEntMan.System<CFStoneOfEncouragementSystem>();
            var listener = SEntMan.System<SpeechListenerSystem>();
            listener.Source = stone;
            listener.Heard = null;
            Assert.That(hands.TryPickupAnyHand(hero, stone, checkActionBlocker: false));
            Assert.That(speaker.NextWhisper, Is.EqualTo(timing.CurTime + TimeSpan.FromSeconds(30)));
            system.Update(0f);
            Assert.That(listener.Heard, Is.Null);
            speaker.NextWhisper = timing.CurTime;
            system.Update(0f);
            Assert.That(listener.Heard?.Message, Is.EqualTo("Keep going. You can do this."));
            Assert.That(listener.Heard?.ObfuscatedMessage, Is.Not.Null);
            Assert.That(speaker.NextWhisper, Is.EqualTo(timing.CurTime + TimeSpan.FromSeconds(30)));
            Assert.That(hands.TryDrop(hero, stone));
            listener.Heard = null;
            speaker.NextWhisper = timing.CurTime;
            system.Update(0f);
            Assert.That(listener.Heard, Is.Null);
        });
    }

    [Test]
    public async Task AShopOrderCannotBuyTheStoneEvenWithEnoughMoney()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var buyer = SEntMan.SpawnAttachedTo("CFStoneOfEncouragementTestHero", map.Local(0, 0));
            var wallet = SEntMan.SpawnAttachedTo("CFWallet", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(buyer, wallet, checkActionBlocker: false));
            var coins = SEntMan.System<CFCoinSystem>();
            coins.PayInto(wallet, buyer, 8000);
            Assert.That(coins.Total(buyer), Is.EqualTo(8000));
            var order = new List<CFShopPurchaseLine> { new() { Prototype = StoneId, Quantity = 1 } };
            Assert.That(SEntMan.System<CFShopSystem>().Buy(buyer, order, 100), Is.Zero);
            Assert.That(coins.Total(buyer), Is.EqualTo(8000));
        });
    }

    [Test]
    public async Task RareAdventureTreasureHasValueButIsNotShopStock()
    {
        await Server.WaitAssertion(() =>
        {
            var common = SEntMan.System<CFAdventureSiteSystem>().LootOf(new[] { new ProtoId<EntityTablePrototype>("CFLootCommon") });
            Assert.That(common[StoneId], Is.GreaterThan(0).And.LessThan(0.01));
            var proto = Server.ProtoMan.Index<EntityPrototype>(StoneId);
            Assert.That(CFCoins.EntityPrice(proto), Is.EqualTo(7500));
            Assert.That(CFCoins.LootOnly(proto, SEntMan.ComponentFactory));
            Assert.That(proto.TryComp<CFItemComponent>(out var item, SEntMan.ComponentFactory));
            Assert.That(item!.Rarity, Is.EqualTo(CFRarity.Rare));
            Assert.That(item.Level, Is.EqualTo(4));
        });
    }
}
