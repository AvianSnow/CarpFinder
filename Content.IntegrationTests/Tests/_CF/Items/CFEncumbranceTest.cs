using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Items;

/// <summary>
/// Player Core's Bulk rules on a real body: what is held, worn and stowed is one pool counted once, ten light items
/// make 1 Bulk rounded down, encumbered is above 5 + Strength and nothing more is picked up above 10 + Strength.
/// Holding or wielding a weapon adds only the weapon. Being hurt slows nobody.
/// </summary>
[TestFixture]
[TestOf(typeof(CFEncumbranceSystem))]
public sealed class CFEncumbranceTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFEncumbranceTestHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 30
    currentHp: 30
  - type: CFAbilityScore
  - type: CFCombatOptions

# A bag with room for anything, that weighs nothing itself, so a test decides the load to the tenth.
- type: entity
  parent: ClothingBackpack
  id: CFEncumbranceTestSack
  components:
  - type: Storage
    grid:
    - 0,0,39,39
  - type: CFBulk
    bulk: 0
";

    private CFDevMap _map = default!;

    private EntityUid Hero(int strength)
    {
        var hero = SEntMan.SpawnAttachedTo("CFEncumbranceTestHero", _map.Local(0, 0));
        SEntMan.GetComponent<CFAbilityScoreComponent>(hero).AbilityModifiers[CFAbility.Strength] = strength;
        return hero;
    }

    private EntityUid Item(string prototype)
    {
        return SEntMan.SpawnAttachedTo(prototype, _map.Local(0, 0));
    }

    /// <summary>Puts an item straight into the bag on the hero's back, whatever the bag's grid has room for.</summary>
    private void Stow(EntityUid hero, EntityUid item)
    {
        SEntMan.System<InventorySystem>().TryGetSlotEntity(hero, "back", out var bag);
        var containers = SEntMan.System<SharedContainerSystem>();
        containers.Insert(item, containers.GetContainer(bag!.Value, "storagebase"), force: true);
    }

    private void GiveKit(EntityUid hero)
    {
        SEntMan.System<StationSpawningSystem>().EquipStartingGear(hero, new ProtoId<StartingGearPrototype>("CFCommonClothes"));
    }

    [Test]
    public async Task WieldingATwoHandedWeaponAddsNoBulk()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int held = 0, wielded = 0;
        bool didWield = false, placeholder = false;
        await Server.WaitPost(() =>
        {
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var hero = Hero(0);

            // A greatsword is 2 Bulk.
            var sword = Item("CFGreatsword");
            hands.TryPickupAnyHand(hero, sword, checkActionBlocker: false);
            held = encumbrance.CarriedTenths(hero);

            didWield = SEntMan.System<SharedWieldableSystem>().TryWield((sword, SEntMan.GetComponent<WieldableComponent>(sword)), hero);
            placeholder = hands.EnumerateHeld(hero).Any(item => SEntMan.HasComponent<VirtualItemComponent>(item));
            wielded = encumbrance.CarriedTenths(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(didWield, "The greatsword is wielded in both hands.");
            Assert.That(placeholder, "Stock fills the second hand with a placeholder.");
            Assert.That(held, Is.EqualTo(2 * CFBulk.One));
            Assert.That(wielded, Is.EqualTo(held), "The second hand on the hilt weighs nothing.");
        });
    }

    /// <summary>
    /// Stock gives things that must not go in a bag the largest sizes (a quiver, a bucket, a mop), and an item with no
    /// Bulk of its own gets one from its size: 3 Bulk for those. So a CarpFinder item of size Large or more says what
    /// it weighs.
    /// </summary>
    [Test]
    public async Task EveryLargeItemStatesItsBulk()
    {
        var missing = new List<string>();
        await Server.WaitPost(() =>
        {
            var factory = SEntMan.ComponentFactory;
            foreach (var proto in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract
                    || !proto.ID.StartsWith("CF")
                    || !proto.TryComp<ItemComponent>(out var item, factory)
                    || proto.TryComp<CFBulkComponent>(out _, factory))
                    continue;

                if (CFBulk.FromItemSize(item.Size.Id) >= CFBulk.One)
                    missing.Add($"{proto.ID} ({item.Size.Id})");
            }
        });

        Assert.That(missing, Is.Empty, "Give each a CFBulk with its Player Core Bulk.");
    }

    [Test]
    [TestCase("CFQuiverFilled")]
    [TestCase("CFBoltCaseFilled")]
    [TestCase("CFFirearmRoundPouchFilled")]
    public async Task AFullAmmunitionContainerIsLight(string prototype)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int tenths = 0, rounds = 0;
        await Server.WaitPost(() =>
        {
            var hero = Hero(0);
            var quiver = Item(prototype);
            SEntMan.System<InventorySystem>().TryEquip(hero, quiver, "belt", force: true);
            rounds = SEntMan.System<SharedContainerSystem>().GetContainer(quiver, "storagebase").ContainedEntities.Count;
            tenths = SEntMan.System<CFEncumbranceSystem>().CarriedTenths(hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(rounds, Is.GreaterThanOrEqualTo(10), "It comes full.");
            Assert.That(tenths, Is.EqualTo(CFBulk.Light), "Player Core: ten arrows, bolts or rounds are light Bulk.");
        });
    }

    [Test]
    public async Task HeldWornAndStowedAreOnePoolCountedOnce()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int carried = 0, expected = 0, big = 0;
        var encumbered = true;
        await Server.WaitPost(() =>
        {
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var hero = Hero(0);
            GiveKit(hero);

            // Everything the hero has, listed by hand: clothes, the bag, what the bag came with.
            var all = new List<EntityUid>();
            foreach (var slot in new[] { "jumpsuit", "shoes", "back" })
            {
                inventory.TryGetSlotEntity(hero, slot, out var worn);
                all.Add(worn!.Value);
            }

            inventory.TryGetSlotEntity(hero, "back", out var bag);
            all.AddRange(SEntMan.System<SharedContainerSystem>().GetContainer(bag!.Value, "storagebase").ContainedEntities);

            // One thing held, one worn, one stowed: 1 Bulk each.
            var sword = Item("CFLongsword");
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, sword, checkActionBlocker: false);
            var armor = Item("CFLeatherArmor");
            inventory.TryEquip(hero, armor, "outerClothing", force: true);
            var toolkit = Item("CFHealersToolkit");
            Stow(hero, toolkit);
            all.Add(sword);
            all.Add(armor);
            all.Add(toolkit);
            big = encumbrance.ItemTenths(sword) + encumbrance.ItemTenths(armor) + encumbrance.ItemTenths(toolkit);

            foreach (var item in all)
            {
                expected += encumbrance.ItemTenths(item);
            }

            carried = encumbrance.CarriedTenths(hero);
            encumbered = CFBulk.IsEncumbered(carried, encumbrance.Strength(hero));
        });

        Assert.Multiple(() =>
        {
            Assert.That(big, Is.EqualTo(3 * CFBulk.One));
            Assert.That(carried, Is.EqualTo(expected), "Each item counts once, wherever it is carried.");
            Assert.That(encumbered, Is.False, "3 Bulk and a few light items is far below 5.");
        });
    }

    [Test]
    public async Task EncumberedAboveFivePlusStrengthAndNoMoreAboveTen()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        int atLimit = 0, over = 0, clumsy = 0, penalty = 0, full = 0;
        bool encumberedAtLimit = true, encumberedOver = false, encumberedAfter = true;
        bool tookHeavy = true, tookLight = false;
        float walkBefore = 0, walkOver = 0, walkAfter = 0;
        await Server.WaitPost(() =>
        {
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var hero = Hero(2);
            var comp = SEntMan.EnsureComponent<CFEncumbranceComponent>(hero);
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            SEntMan.System<InventorySystem>().TryEquip(hero, Item("CFEncumbranceTestSack"), "back", force: true);

            // Strength +2: encumbered above 7 Bulk. Three greatswords in the bag and a longsword in hand are 7 Bulk,
            // and nine daggers are 9 light.
            for (var i = 0; i < 3; i++)
            {
                Stow(hero, Item("CFGreatsword"));
            }

            for (var i = 0; i < 9; i++)
            {
                Stow(hero, Item("CFDagger"));
            }

            hands.TryPickupAnyHand(hero, Item("CFLongsword"), checkActionBlocker: false);

            // Now 7 Bulk and 9 light.
            encumbrance.Refresh((hero, comp));
            atLimit = encumbrance.CarriedTenths(hero);
            encumberedAtLimit = encumbrance.IsEncumbered(hero);
            walkBefore = speed.WalkSpeedModifier;

            // One more light item makes 8 Bulk.
            var dagger = Item("CFDagger");
            hands.TryPickupAnyHand(hero, dagger, checkActionBlocker: false);
            encumbrance.Refresh((hero, comp));
            over = encumbrance.CarriedTenths(hero);
            encumberedOver = encumbrance.IsEncumbered(hero);
            clumsy = SEntMan.System<CFConditionSystem>().Clumsy(hero);
            penalty = SEntMan.System<CFArmorSystem>().SpeedPenalty(hero);
            walkOver = speed.WalkSpeedModifier;

            hands.TryDrop(hero, dagger, checkActionBlocker: false);
            encumbrance.Refresh((hero, comp));
            encumberedAfter = encumbrance.IsEncumbered(hero);
            walkAfter = speed.WalkSpeedModifier;

            // The most is 10 + 2. From 7 Bulk and 9 light, two greatswords and a dagger make exactly 12 Bulk, with
            // the off hand free.
            Stow(hero, Item("CFGreatsword"));
            Stow(hero, Item("CFGreatsword"));
            Stow(hero, Item("CFDagger"));

            encumbrance.Refresh((hero, comp));
            full = encumbrance.CarriedTenths(hero);
            tookHeavy = hands.TryPickupAnyHand(hero, Item("CFLongsword"));
            tookLight = hands.TryPickupAnyHand(hero, Item("CFDagger"));
        });

        Assert.Multiple(() =>
        {
            Assert.That(atLimit, Is.EqualTo(7 * CFBulk.One + 9), "7 Bulk and 9 light.");
            Assert.That(encumberedAtLimit, Is.False, "Nine light items do not round up, and 7 Bulk is not above 5 + 2.");
            Assert.That(over, Is.EqualTo(8 * CFBulk.One));
            Assert.That(encumberedOver, "8 Bulk is above 5 + 2.");
            Assert.That(clumsy, Is.EqualTo(1), "Encumbered is clumsy 1.");
            Assert.That(penalty, Is.EqualTo(-10), "And 10 feet slower.");
            Assert.That(walkOver, Is.LessThan(walkBefore));
            Assert.That(encumberedAfter, Is.False);
            Assert.That(walkAfter, Is.EqualTo(walkBefore));
            Assert.That(full, Is.EqualTo(12 * CFBulk.One));
            Assert.That(tookHeavy, Is.False, "1 Bulk more would be 13, above 10 + 2.");
            Assert.That(tookLight, "A light item still fits: 12 Bulk and 1 light is 12.");
        });
    }

    [Test]
    public async Task BeingBadlyHurtSlowsNobody()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        bool heroHasStock = false, strangerHasStock = false;
        float heroWalk = 0, heroSprint = 0, strangerWalk = 0, strangerSprint = 0;
        await Server.WaitPost(() =>
        {
            var movement = SEntMan.System<MovementSpeedModifierSystem>();

            // A character at 3 of 30 Hit Points: the stock bar it mirrors onto is nearly full.
            var hero = Hero(0);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            combat.CurrentHp = 3;
            SEntMan.System<CFDyingSystem>().SyncHealthBar(hero, combat);
            movement.RefreshMovementSpeedModifiers(hero);
            heroHasStock = SEntMan.HasComponent<SlowOnDamageComponent>(hero);
            var heroSpeed = SEntMan.GetComponent<MovementSpeedModifierComponent>(hero);
            heroWalk = heroSpeed.WalkSpeedModifier;
            heroSprint = heroSpeed.SprintSpeedModifier;

            // A stock body nobody has fought, with 90 stock damage.
            var stranger = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            var damage = new DamageSpecifier();
            damage.DamageDict["Blunt"] = 90;
            SEntMan.System<DamageableSystem>().SetDamage(stranger, damage);
            movement.RefreshMovementSpeedModifiers(stranger);
            strangerHasStock = SEntMan.HasComponent<SlowOnDamageComponent>(stranger);
            var strangerSpeed = SEntMan.GetComponent<MovementSpeedModifierComponent>(stranger);
            strangerWalk = strangerSpeed.WalkSpeedModifier;
            strangerSprint = strangerSpeed.SprintSpeedModifier;
        });

        Assert.Multiple(() =>
        {
            Assert.That(heroHasStock && strangerHasStock, "Both bodies have stock's slowdown, which would halve their speed.");
            Assert.That(heroWalk, Is.EqualTo(1f));
            Assert.That(heroSprint, Is.EqualTo(1f));
            Assert.That(strangerWalk, Is.EqualTo(1f));
            Assert.That(strangerSprint, Is.EqualTo(1f));
        });
    }
}
