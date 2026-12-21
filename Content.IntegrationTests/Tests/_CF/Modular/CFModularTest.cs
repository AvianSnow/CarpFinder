using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Content.Server.CF.Crafting;
using Content.Shared.CF.Crafting;
using Content.Shared.Placeable;
using Robust.Shared.Physics.Systems;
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
[TestOf(typeof(CFWorkbenchSystem))]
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

    private Entity<CFModularComponent> SpawnModular(string id)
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
            var vest = SpawnModular("CFModularTestVest");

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
            var vest = SpawnModular("CFModularTestVest");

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
            var vest = SpawnModular("CFModularTestVest");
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
            var vest = SpawnModular("CFModularTestVestDressed");
            Assert.That(vest.Comp.Installed["Arms"].Id, Is.EqualTo("CFModularTestBracers"));
            Assert.That(vest.Comp.Installed["Legs"].Id, Is.EqualTo("CFModularTestPants"));
        });
    }

    [Test]
    public async Task EveryPartResolvesItsSprite()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var resources = Server.ResolveDependency<IResourceManager>();
            foreach (var part in prototypes.EnumeratePrototypes<CFModularPartPrototype>())
            {
                Assert.That(prototypes.HasIndex(part.Slot), $"{part.ID}: no slot {part.Slot}");
                if (part.RsiPath is not { } rsi)
                    continue;

                var meta = SpriteSpecifierSerializer.TextureRoot / rsi / "meta.json";
                Assert.That(resources.TryContentFileRead(meta, out var stream), $"{part.ID}: no {meta}");
                using var json = JsonDocument.Parse(stream);
                var states = json.RootElement.GetProperty("states").EnumerateArray()
                    .Select(state => state.GetProperty("name").GetString()).ToHashSet();
                Assert.That(states, Does.Contain(part.IconState), $"{part.ID}: no icon state {part.IconState}");
                if (part.EquippedState != null)
                    Assert.That(states, Does.Contain(part.EquippedState), $"{part.ID}: no worn state {part.EquippedState}");
            }
        });
    }

    [Test]
    public async Task LeatherArmorTakesHanzsPieces()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            var armor = SpawnModular("CFLeatherArmor");
            Assert.That(armor.Comp.Bench.Id, Is.EqualTo("CFRecipeSewing"));
            foreach (var (slot, part) in new (string, string)[]
                     {
                         ("Arms", "CFLeatherBracers"), ("Arms", "CFLeatherSleeves"), ("Chest", "CFLeatherStraps"),
                         ("Legs", "CFLeatherPants"), ("Legs", "CFLeatherSkirt"),
                     })
            {
                Assert.That(modular.TrySet(armor, slot, part), $"{part} goes on the {slot}");
            }
        });
    }

    /// <summary>A bench with the item on it, after the placer has noticed it.</summary>
    private async Task<(Entity<CFWorkbenchComponent> Bench, Entity<CFModularComponent> Item)> OnBench(string bench, string item)
    {
        Entity<CFWorkbenchComponent> station = default;
        Entity<CFModularComponent> placed = default;
        await Server.WaitPost(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(bench, _map.Local(0, 0));
            station = (uid, SEntMan.GetComponent<CFWorkbenchComponent>(uid));
            placed = SpawnModular(item);
            SEntMan.System<SharedPhysicsSystem>().WakeBody(placed);
        });

        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ItemPlacerComponent>(station).PlacedEntities, Does.Contain(placed.Owner)));
        return (station, placed);
    }

    [Test]
    public async Task ABenchListsWhatItCanDress()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var (sewing, vest) = await OnBench("CFWorkbenchSewing", "CFModularTestVest");
        await Server.WaitAssertion(() =>
        {
            var workbench = SEntMan.System<CFWorkbenchSystem>();
            var listed = workbench.Modular(sewing);
            Assert.That(listed, Has.Count.EqualTo(1));
            Assert.That(listed[0].Item, Is.EqualTo(SEntMan.GetNetEntity(vest)));
            Assert.That(listed[0].Slots, Is.EqualTo(vest.Comp.Slots));
        });
    }

    [Test]
    public async Task AnAnvilDoesNotDressLeather()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var (anvil, vest) = await OnBench("CFWorkbenchAnvil", "CFModularTestVest");
        await Server.WaitAssertion(() =>
        {
            var workbench = SEntMan.System<CFWorkbenchSystem>();
            Assert.That(workbench.Modular(anvil), Is.Empty);

            var actor = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            var message = new CFWorkbenchModularMessage(SEntMan.GetNetEntity(vest), "Arms", "CFModularTestBracers")
                { Actor = actor, UiKey = CFWorkbenchUiKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(anvil.Owner, message);
            Assert.That(vest.Comp.Installed, Is.Empty);
        });
    }

    [Test]
    public async Task TheMessageSetsAPieceOnTheRightBench()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var (sewing, vest) = await OnBench("CFWorkbenchSewing", "CFModularTestVest");
        await Server.WaitAssertion(() =>
        {
            var actor = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            var set = new CFWorkbenchModularMessage(SEntMan.GetNetEntity(vest), "Arms", "CFModularTestBracers")
                { Actor = actor, UiKey = CFWorkbenchUiKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(sewing.Owner, set);
            Assert.That(vest.Comp.Installed["Arms"].Id, Is.EqualTo("CFModularTestBracers"));

            // An item that is not on this bench is left alone.
            var elsewhereUid = SEntMan.SpawnAttachedTo("CFModularTestVest", _map.Local(1, 1));
            Entity<CFModularComponent> elsewhere = (elsewhereUid, SEntMan.GetComponent<CFModularComponent>(elsewhereUid));
            var far = new CFWorkbenchModularMessage(SEntMan.GetNetEntity(elsewhere), "Arms", "CFModularTestBracers")
                { Actor = actor, UiKey = CFWorkbenchUiKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(sewing.Owner, far);
            Assert.That(elsewhere.Comp.Installed, Is.Empty);

            var clear = new CFWorkbenchModularMessage(SEntMan.GetNetEntity(vest), "Arms", null)
                { Actor = actor, UiKey = CFWorkbenchUiKey.Key };
            SEntMan.EventBus.RaiseLocalEvent(sewing.Owner, clear);
            Assert.That(vest.Comp.Installed, Is.Empty);
        });
    }
}

/// <summary>What a connected client draws for an item's pieces.</summary>
[TestFixture]
[TestOf(typeof(Content.Client.CF.Modular.CFClientModularSystem))]
public sealed class CFModularClientTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: modularPart
  id: CFModularClientTestBracers
  name: cf-modular-test-part
  slot: Arms
  group: CFModularClientTestVest
  rsiPath: _CF/Clothing/OuterClothing/LeatherArmor/bracers.rsi
  equippedState: equipped-vest
  iconState: icon-vest

- type: entity
  parent: CFLeatherArmor
  id: CFModularClientTestVest
  components:
  - type: CFModular
    group: CFModularClientTestVest
    bench: CFRecipeSewing
    slots: [ Arms ]
";

    [Test]
    public async Task InstalledPiecesAddIconLayers()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid vest = default;

        await Server.WaitPost(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, mob);
            vest = SEntMan.SpawnAttachedTo("CFModularClientTestVest", map.Local(1, 0));
        });
        await Pair.RunTicksSync(20);

        await Server.WaitPost(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            Assert.That(modular.TrySet((vest, SEntMan.GetComponent<CFModularComponent>(vest)), "Arms", "CFModularClientTestBracers"));
        });
        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var client = CEntMan.GetEntity(SEntMan.GetNetEntity(vest));
            var sprite = CEntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(client);
            var sprites = CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((client, sprite), "cf-modular-icon-Arms-0", out _, false),
                "The bracers' icon layer is on the vest.");
        });

        await Server.WaitPost(() =>
        {
            var modular = SEntMan.System<CFModularSystem>();
            Assert.That(modular.TrySet((vest, SEntMan.GetComponent<CFModularComponent>(vest)), "Arms", null));
        });
        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var client = CEntMan.GetEntity(SEntMan.GetNetEntity(vest));
            var sprite = CEntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(client);
            var sprites = CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((client, sprite), "cf-modular-icon-Arms-0", out _, false), Is.False,
                "Taking the bracers off takes the layer away.");
        });
    }

    [Test]
    public async Task WornPiecesDrawOverTheArmor()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, mob);
            var vest = SEntMan.SpawnAttachedTo("CFModularClientTestVest", map.Local(0, 0));
            var modular = SEntMan.System<CFModularSystem>();
            Assert.That(modular.TrySet((vest, SEntMan.GetComponent<CFModularComponent>(vest)), "Arms", "CFModularClientTestBracers"));
            var inventory = SEntMan.System<Content.Shared.Inventory.InventorySystem>();
            Assert.That(inventory.TryEquip(mob, vest, "outerClothing", silent: true, force: true));
        });
        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var wearer = CEntMan.GetEntity(SEntMan.GetNetEntity(mob));
            var sprite = CEntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(wearer);
            var sprites = CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((wearer, sprite), "outerClothing-0", out var armor, false), "The vest is drawn.");
            Assert.That(sprites.LayerMapTryGet((wearer, sprite), "cf-modular-worn-outerClothing-Arms", out var bracers, false),
                "The bracers are drawn on the wearer.");
            Assert.That(bracers, Is.GreaterThan(armor), "The bracers are drawn over the vest, not under it.");
        });
    }
}
