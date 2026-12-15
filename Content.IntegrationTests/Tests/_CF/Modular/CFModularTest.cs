using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.CF.Modular;
using Content.Shared.CF.Shop;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Modular;

/// <summary>Cosmetic pieces on armor and weapons: slots, the free choice per slot, and presets.</summary>
[TestFixture]
[TestOf(typeof(CFModularSystem))]
public sealed class CFModularTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: modularPart
  id: CFModularTestBracers
  name: cf-modular-test-part
  slot: Arms
  group: CFModularTestVest

- type: modularPart
  id: CFModularTestPants
  name: cf-modular-test-part
  slot: Legs
  group: CFModularTestVest

- type: modularPart
  id: CFModularTestGuard
  name: cf-modular-test-part
  slot: Guard
  group: CFModularTestBlade

- type: entity
  parent: CFLeatherArmor
  id: CFModularTestVest
  components:
  - type: CFModular
    group: CFModularTestVest
    bench: CFRecipeSewing
    slots: [ Arms, Chest, Legs ]

- type: entity
  parent: CFModularTestVest
  id: CFModularTestVestDressed
  components:
  - type: CFModular
    group: CFModularTestVest
    bench: CFRecipeSewing
    slots: [ Arms, Chest, Legs ]
    preset: [ CFModularTestBracers, CFModularTestPants ]
";

    private CFDevMap _map = default!;

    private Entity<CFModularComponent> Spawn(string id)
    {
        var uid = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
        return (uid, SEntMan.GetComponent<CFModularComponent>(uid));
    }

    [Test]
    public async Task SettingAPieceInstallsItAndNoneRemovesIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            var vest = Spawn("CFModularTestVest");

            Assert.That(modular.TrySet(vest, "Arms", "CFModularTestBracers"));
            Assert.That(vest.Comp.Installed["Arms"].Id, Is.EqualTo("CFModularTestBracers"));

            Assert.That(modular.TrySet(vest, "Arms", null));
            Assert.That(vest.Comp.Installed.ContainsKey("Arms"), Is.False);

            // None on an empty slot changes nothing and is not an error.
            Assert.That(modular.TrySet(vest, "Legs", null));
        });
    }

    [Test]
    public async Task APieceForAnotherSlotOrGroupIsRefused()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            var vest = Spawn("CFModularTestVest");

            Assert.That(modular.TrySet(vest, "Legs", "CFModularTestBracers"), Is.False, "Bracers are for the arms.");
            Assert.That(modular.TrySet(vest, "Guard", "CFModularTestGuard"), Is.False, "The vest has no guard slot.");
            Assert.That(modular.TrySet(vest, "Arms", "CFModularTestGuard"), Is.False, "A guard is for blades.");
            Assert.That(modular.TrySet(vest, "Arms", "CFNoSuchPart"), Is.False);
            Assert.That(vest.Comp.Installed, Is.Empty);
        });
    }

    [Test]
    public async Task APieceChangesNoNumber()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            var vest = Spawn("CFModularTestVest");
            var armor = SEntMan.GetComponent<CFArmorComponent>(vest);
            var (ac, dexCap, check) = (armor.AcBonus, armor.DexCap, armor.CheckPenalty);
            var price = SEntMan.GetComponent<CFItemPriceComponent>(vest).Copper;
            var bulk = SEntMan.GetComponent<CFBulkComponent>(vest).Bulk;

            Assert.That(modular.TrySet(vest, "Arms", "CFModularTestBracers"));
            Assert.That(modular.TrySet(vest, "Legs", "CFModularTestPants"));

            Assert.That(armor.AcBonus, Is.EqualTo(ac));
            Assert.That(armor.DexCap, Is.EqualTo(dexCap));
            Assert.That(armor.CheckPenalty, Is.EqualTo(check));
            Assert.That(SEntMan.GetComponent<CFItemPriceComponent>(vest).Copper, Is.EqualTo(price));
            Assert.That(SEntMan.GetComponent<CFBulkComponent>(vest).Bulk, Is.EqualTo(bulk));
        });
    }

    [Test]
    public async Task APresetIsInstalledAtMapInit()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var vest = Spawn("CFModularTestVestDressed");
            Assert.That(vest.Comp.Installed["Arms"].Id, Is.EqualTo("CFModularTestBracers"));
            Assert.That(vest.Comp.Installed["Legs"].Id, Is.EqualTo("CFModularTestPants"));
        });
    }
}
