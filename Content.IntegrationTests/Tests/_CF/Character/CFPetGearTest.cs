using System.Collections.Generic;
using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Verbs;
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
    private static readonly ProtoId<CFPetPrototype> PetHorseId = "CFPetHorse";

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
    public async Task EveryPetWearsItsGearAndCompanionsWearBarding()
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

                if (pet.Kind == CFPetKind.Companion)
                {
                    SEntMan.GetComponent<CFCompanionComponent>(body).PetId = pet.ID;
                    var armor = SEntMan.SpawnAttachedTo("CFLightBarding", map.Local(0, 0));
                    if (!spawn.WearPetGear(body, armor) || !inventory.TryGetSlotEntity(body, "outerClothing", out var worn) || worn != armor)
                        unworn.Add(pet.Entity + " (barding)");
                    SEntMan.DeleteEntity(armor);
                }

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

    [TestCase("light", 40)]
    [TestCase("heavy", 35)]
    public async Task WornBardingMatchesPreviewAndComesOffAfterLeveling(string kind, int speed)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owner = SEntMan.SpawnAttachedTo("CFPetGearTestMaster", map.Local(0, 0));
            var build = new CFCharacterBuildData
            {
                Class = "Champion", ClassFeat = "CFFaithfulSteed", PetId = "CFPetHorse", PetBarding = kind,
            };
            var horse = Server.ProtoMan.Index(PetHorseId);
            SEntMan.System<CFCharacterSpawnSystem>().EnsureCompanion(owner, build, 1);
            var query = SEntMan.EntityQueryEnumerator<CFCompanionComponent>();
            var uid = EntityUid.Invalid;
            while (query.MoveNext(out var candidate, out var companion))
            {
                if (companion.Summoner == owner)
                    uid = candidate;
            }

            Assert.That(uid.Valid);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(uid);
            var move = SEntMan.GetComponent<MovementSpeedModifierComponent>(uid);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(uid, "outerClothing", out var armor));
            Assert.That(SEntMan.GetComponent<CFBardingComponent>(armor!.Value).Kind, Is.EqualTo(kind));
            Assert.That(combat.ArmorClass, Is.EqualTo(CFPetMath.Present(horse, build, null).ArmorClass));
            Assert.That(combat.SpeedFeet, Is.EqualTo(speed));
            Assert.That(move.BaseSprintSpeed, Is.EqualTo(4.5f * speed / 25f).Within(0.001f));

            var master = SEntMan.GetComponent<CFCombatantComponent>(owner);
            master.Level = build.Level = 3;
            SEntMan.System<CFCompanionSystem>().MatchOwnerLevel(owner, master);
            Assert.That(combat.ArmorClass, Is.EqualTo(CFPetMath.Present(horse, build, null).ArmorClass));
            Assert.That(inventory.TryUnequip(uid, "outerClothing"));
            Assert.That(combat.ArmorClass, Is.EqualTo(CFPetMath.Present(horse, build, null, false).ArmorClass));
            Assert.That(combat.SpeedFeet, Is.EqualTo(40));
            Assert.That(move.BaseSprintSpeed, Is.EqualTo(7.2f).Within(0.001f));
        });
    }

    [Test]
    public async Task OnlyTheOwnerCanFitAndRemoveRatArmorByVerb()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var master = SEntMan.SpawnAttachedTo("CFPetGearTestMaster", map.Local(0, 0));
            var foe = SEntMan.SpawnAttachedTo("CFPetGearTestFoe", map.Local(2, 0));
            var rat = SEntMan.SpawnAttachedTo("CFFamiliarBodyRat", map.Local(1, 0));
            SEntMan.System<CFCompanionSystem>().Bind(master, rat);
            SEntMan.GetComponent<CFCompanionComponent>(rat).PetId = "CFFamiliarRat";
            var combat = SEntMan.GetComponent<CFCombatantComponent>(rat);
            var ac = combat.ArmorClass;
            var armor = SEntMan.SpawnAttachedTo("CFRatArmor", map.Local(0, 0));
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(master, armor, "outerClothing", silent: true), Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(master, armor));

            Verb Find(EntityUid actor, string text) => SEntMan.System<SharedVerbSystem>()
                .GetLocalVerbs(rat, actor, typeof(EquipmentVerb)).SingleOrDefault(v => v.Text == text);

            Find(master, "Fit barding")!.Act!();
            Assert.That(combat.ArmorClass, Is.EqualTo(ac + 1));
            Assert.That(Find(foe, "Remove barding"), Is.Null);
            Find(master, "Remove barding")!.Act!();
            Assert.That(combat.ArmorClass, Is.EqualTo(ac));
            Assert.That(inventory.TryGetSlotEntity(rat, "outerClothing", out _), Is.False);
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
