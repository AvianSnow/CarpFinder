using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Classes;

/// <summary>Implements worn or attached: they work anywhere on the person, but not from inside a bag.</summary>
[TestFixture]
[TestOf(typeof(CFImplementSystem))]
public sealed class CFImplementWearTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFWearTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 500
    currentHp: 500
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
    maxActions: 30
";

    private CFDevMap _map = default!;

    private CFImplementSystem Implements => SEntMan.System<CFImplementSystem>();

    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private InventorySystem Inventory => SEntMan.System<InventorySystem>();

    private EntityUid Spawn(string id = "CFWearTestHero")
    {
        return SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
    }

    private EntityUid Wear(EntityUid hero, string id, string slot)
    {
        var item = Spawn(id);
        Assert.That(Inventory.TryEquip(hero, item, slot, silent: true, force: true), slot);
        return item;
    }

    [TestCase("belt")]
    [TestCase("neck")]
    [TestCase("pocket1")]
    public async Task AWornImplementCounts(string slot)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Wear(hero, "CFImplementBell", slot);
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell));
            Assert.That(Implements.HoldsImplement(hero));
        });
    }

    [Test]
    public async Task ABackpackedImplementDoesNot()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var bag = Wear(hero, "ClothingBackpack", "back");
            var bell = Spawn("CFImplementBell");
            var storage = SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            Assert.That(storage.Insert(bag, bell, out _, playSound: false));
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell), Is.False);
            Assert.That(Implements.HoldsImplement(hero), Is.False);
        });
    }

    [Test]
    public async Task EmpowersWithAWornImplementAndOneSword()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            Wear(hero, "CFImplementAmulet", "neck");
            Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFLongsword")));
            Assert.That(Implements.Empowers(hero));
            Assert.That(Hands.TryPickupAnyHand(hero, Spawn("CFLongsword")));
            Assert.That(Implements.Empowers(hero), Is.False);
        });
    }

    [Test]
    public async Task AWornLanternHasTheAdeptRadius()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid lantern = default;
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            lantern = Wear(hero, "CFImplementLantern", "belt");
            SEntMan.System<CFLanternSystem>().Upgrade(hero);
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<PointLightComponent>(lantern).Radius,
                Is.EqualTo(CFLanternSystem.AdeptFeet / CFMelee.FeetPerTile).Within(0.01f)));
    }

    private CFImplementAttachSystem Attach => SEntMan.System<CFImplementAttachSystem>();

    private EntityUid Held(EntityUid hero, string id)
    {
        var item = Spawn(id);
        Assert.That(Hands.TryPickupAnyHand(hero, item), id);
        return item;
    }

    [TestCase("CFLongsword")]
    [TestCase("CFSteelShield")]
    public async Task AttachedToSomethingHeldItCounts(string host)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var item = Held(hero, host);
            var bell = Held(hero, "CFImplementBell");
            Assert.That(Attach.TryAttach(hero, bell, item));
            Assert.That(Hands.IsHolding(hero, bell), Is.False);
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell));
        });
    }

    [Test]
    public async Task AttachedToWornArmorItCounts()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var armor = Wear(hero, "CFLeatherArmor", "outerClothing");
            var bell = Held(hero, "CFImplementBell");
            Assert.That(Attach.TryAttach(hero, bell, armor));
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell));
        });
    }

    [Test]
    public async Task OneImplementAHostAndNeverTheWardingShield()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var sword = Held(hero, "CFLongsword");
            var bell = Held(hero, "CFImplementBell");
            Assert.That(Attach.TryAttach(hero, bell, sword));

            var amulet = Held(hero, "CFImplementAmulet");
            Assert.That(Attach.TryAttach(hero, amulet, sword), Is.False);
            Assert.That(Hands.IsHolding(hero, amulet));
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell));
            Assert.That(Hands.TryDrop(hero, amulet, checkActionBlocker: false));

            var shield = Held(hero, "CFImplementShield");
            Assert.That(Attach.TryAttach(hero, shield, sword), Is.False);
            Assert.That(Hands.IsHolding(hero, shield));
        });
    }

    [Test]
    public async Task DetachingPutsItBackInHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            var sword = Held(hero, "CFLongsword");
            var bell = Held(hero, "CFImplementBell");
            Assert.That(Attach.TryAttach(hero, bell, sword));
            Assert.That(Attach.TryDetach(hero, sword));
            Assert.That(Hands.IsHolding(hero, bell));
            Assert.That(Attach.TryDetach(hero, sword), Is.False);
        });
    }

    [Test]
    public async Task ADroppedHostStopsCountingAndADestroyedOneDropsIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid sword = default, bell = default;
        await Server.WaitAssertion(() =>
        {
            var hero = Spawn();
            sword = Held(hero, "CFLongsword");
            bell = Held(hero, "CFImplementBell");
            Assert.That(Attach.TryAttach(hero, bell, sword));
            Assert.That(Hands.TryDrop(hero, sword, checkActionBlocker: false));
            Assert.That(Implements.IsHolding(hero, CFImplementKind.Bell), Is.False);
            SEntMan.DeleteEntity(sword);
            Assert.That(SEntMan.EntityExists(bell));
            Assert.That(SEntMan.System<Robust.Shared.Containers.SharedContainerSystem>().IsEntityInContainer(bell), Is.False);
        });
    }
}
