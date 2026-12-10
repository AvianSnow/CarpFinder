using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Shared.CF.Companions;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>Pets wear the collar and saddlebags chosen for them, and their master can open the bags.</summary>
[TestFixture]
[TestOf(typeof(CFSaddlebagsSystem))]
public sealed class CFPetGearTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private const string Collar = "CFPetCollarItem";
    private const string Saddlebags = "CFPetSaddlebagsItem";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFPetGearTestMaster
  components:
  - type: CFCombatant
    level: 1
    maxHp: 50
    currentHp: 50
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers

- type: entity
  parent: CFPetGearTestMaster
  id: CFPetGearTestFoe
  components:
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''
";

    [Test]
    public async Task EveryPetWearsACollarAndSaddlebags()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var unworn = new List<string>();
        var count = 0;
        await Server.WaitPost(() =>
        {
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var seen = new HashSet<string>();
            foreach (var pet in Server.ProtoMan.EnumeratePrototypes<CFPetPrototype>())
            {
                if (!Server.ProtoMan.HasIndex<EntityPrototype>(pet.Entity) || !seen.Add(pet.Entity))
                    continue;

                count++;
                var body = SEntMan.SpawnAttachedTo(pet.Entity, map.Local(0, 0));
                var collar = SEntMan.SpawnAttachedTo(Collar, map.Local(0, 0));
                var bags = SEntMan.SpawnAttachedTo(Saddlebags, map.Local(0, 0));
                if (!spawn.WearPetGear(body, collar) || !inventory.TryGetSlotEntity(body, "neck", out var neck) || neck != collar)
                    unworn.Add(pet.Entity + " (collar)");
                if (!spawn.WearPetGear(body, bags) || !inventory.TryGetSlotEntity(body, "back", out var back) || back != bags)
                    unworn.Add(pet.Entity + " (saddlebags)");

                SEntMan.DeleteEntity(body);
                SEntMan.DeleteEntity(collar);
                SEntMan.DeleteEntity(bags);
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(unworn, Is.Empty, "Every pet body has the CFPet template: a stock body with its own names it again.");
        });
    }

    [Test]
    public async Task SaddlebagsHoldThingsAndAreForPetsOnly()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFPetGearTestMaster", map.Local(0, 0));
            var bags = SEntMan.SpawnAttachedTo(Saddlebags, map.Local(0, 0));
            Assert.That(SEntMan.HasComponent<StorageComponent>(bags), "Saddlebags are a bag.");

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(master, bags, "back", silent: true), Is.False, "A person cannot wear them.");
        });
    }

    [Test]
    public async Task TheMasterOpensThePetsSaddlebagsAndAFoeCannot()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid master = default, foe = default, pet = default, bags = default;
        await Server.WaitPost(() =>
        {
            master = SEntMan.SpawnAttachedTo("CFPetGearTestMaster", map.Local(0, 0));
            foe = SEntMan.SpawnAttachedTo("CFPetGearTestFoe", map.Local(2, 0));
            pet = SEntMan.SpawnAttachedTo("CFCompanionWolf", map.Local(1, 0));
            SEntMan.System<CFCompanionSystem>().Bind(master, pet);
            bags = SEntMan.SpawnAttachedTo(Saddlebags, map.Local(1, 0));
            Assert.That(SEntMan.System<CFCharacterSpawnSystem>().WearPetGear(pet, bags));

            SEntMan.System<SharedStorageSystem>().OpenStorageUI(bags, master);
            SEntMan.System<SharedStorageSystem>().OpenStorageUI(bags, foe);
        });

        // The window's range check runs each tick: stock would close it, the bags being in another creature's slot.
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<CFSaddlebagsSystem>().WornBy(bags), Is.EqualTo(pet));
                Assert.That(interaction.IsAccessible(master, bags), "Its master can reach into them.");
                Assert.That(ui.IsUiOpen(bags, StorageComponent.StorageUiKey.Key, master), "The master's window stays open.");
                Assert.That(interaction.IsAccessible(foe, bags), Is.False, "A foe has to strip them off.");
                Assert.That(ui.IsUiOpen(bags, StorageComponent.StorageUiKey.Key, foe), Is.False);
            });
        });
    }
}
