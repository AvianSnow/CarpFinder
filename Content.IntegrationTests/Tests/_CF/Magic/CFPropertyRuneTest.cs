using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Items;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Server.CF.Shop;
using Content.Server.Hands.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>Property runes on weapons, armor, clothes and clan daggers, and reinforcing runes on shields.</summary>
[TestFixture]
public sealed class CFPropertyRuneTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 1);

    /// <summary>One of each thing a rune could go on.</summary>
    private static readonly string[] Hosts =
    {
        "CFLongsword", "CFSpear", "CFClanDagger", "CFWarhammer", "CFLeatherArmor", "CFBreastplate", "CFHalfPlate",
        "CFClothingCommonOutfit", "CFClothingCommonShoes",
    };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFPropRuneHero
  components:
  - type: CFCombatant
    level: 5
    armorClass: 10
    maxHp: 5000
    currentHp: 5000
    printedAttack: 100
    printedReflex: -60
    printedWill: -60
    printedFortitude: -60
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFActionPool
  - type: CFFaction
    faction: Neutral

- type: entity
  parent: CFPropRuneHero
  id: CFPropRuneFoe
  components:
  - type: CFCombatant
    level: 5
    armorClass: 10
    maxHp: 100000
    currentHp: 100000
    printedAttack: 0
    printedReflex: -60
    printedWill: -60
    printedFortitude: -60
    thinkingTimer: 0
  - type: CFFaction
    faction: Monster
";

    private CFDevMap _map = default!;

    private T Sys<T>() where T : IEntitySystem => SEntMan.System<T>();
    private T Get<T>(EntityUid uid) where T : IComponent => SEntMan.GetComponent<T>(uid);
    private int Hp(EntityUid uid) => Get<CFCombatantComponent>(uid).CurrentHp;
    private EntityUid At(string id, int x = 0) => SEntMan.SpawnAttachedTo(id, _map.Local(x, 0));

    private Task Seconds(float seconds) =>
        Pair.RunTicksSync((int) (Server.ResolveDependency<IGameTiming>().TickRate * seconds));

    private void Etch(EntityUid item, string rune)
    {
        var id = "CFRuneItem" + rune;
        Assert.That(Server.ProtoMan.Index<EntityPrototype>(id).TryComp(out CFRuneItemComponent data, SEntMan.ComponentFactory));
        Assert.That(Sys<CFRuneSystem>().CanAttach(item, data), $"{rune} on {Name(item)}");
        Sys<CFRuneSystem>().Attach(item, id, EntityUid.Invalid);
    }

    private bool Fits(EntityUid item, string rune)
    {
        Server.ProtoMan.Index<EntityPrototype>("CFRuneItem" + rune).TryComp(out CFRuneItemComponent data, SEntMan.ComponentFactory);
        return Sys<CFRuneSystem>().CanAttach(item, data);
    }

    private string Name(EntityUid uid) => Get<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;

    /// <summary>With both slots a level 10 character can have.</summary>
    private EntityUid Blank(string id)
    {
        var item = At(id);
        if (SEntMan.HasComponent<CFWeaponComponent>(item))
            SEntMan.EnsureComponent<CFWeaponRunesComponent>(item).Potency = 2;
        else if (SEntMan.HasComponent<CFArmorComponent>(item))
            SEntMan.EnsureComponent<CFArmorRunesComponent>(item).Potency = 2;

        return item;
    }

    private EntityUid Armed(string weapon, params string[] runes)
    {
        var item = Blank(weapon);
        foreach (var rune in runes)
        {
            Etch(item, rune);
        }

        return item;
    }

    private void Hold(EntityUid hero, EntityUid item) =>
        Assert.That(Sys<SharedHandsSystem>().TryPickupAnyHand(hero, item, checkActionBlocker: false));

    private void Wear(EntityUid hero, EntityUid item, string slot) =>
        Assert.That(Sys<InventorySystem>().TryEquip(hero, item, slot, silent: true, force: true));

    private void Strike(EntityUid hero, EntityUid foe, EntityUid weapon, int times = 1)
    {
        Assert.That(Sys<CFWeaponSystem>().TryStats(weapon, out var stats));
        for (var i = 0; i < times; i++)
        {
            Sys<CFStrikeSystem>().PerformStrike(hero, foe, stats, weapon, melee: true, countMap: false, fixedMap: 0);
        }
    }

    private bool Persists(EntityUid uid, string type) => Sys<CFBonusSystem>().PersistentAverage(uid, type) > 0f;

    private Entity<Content.Shared.Actions.Components.ActionComponent> Action(EntityUid hero, string id) =>
        Sys<SharedActionsSystem>().GetActions(hero).Single(action => Name(action) == id);

    [Test]
    public async Task EveryRuneCanBeBoughtMadeAndPutOnSomething()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var rune in Server.ProtoMan.EnumeratePrototypes<CFPropertyRunePrototype>())
                {
                    // Some belong to one weapon alone and have no price.
                    if (rune.Price == 0)
                        continue;

                    var id = "CFRuneItem" + rune.ID;
                    Assert.That(Server.ProtoMan.HasIndex<EntityPrototype>(id), $"No item for {rune.ID}");
                    Assert.That(Server.ProtoMan.HasIndex<CFCraftingRecipePrototype>("Attach" + rune.ID), $"No recipe for {rune.ID}");
                    Assert.That(Server.ProtoMan.Index<EntityPrototype>(id).TryComp(out CFItemComponent item, SEntMan.ComponentFactory));
                    Assert.That(item.Level, Is.EqualTo(rune.Level), rune.ID);

                    var fits = false;
                    foreach (var host in Hosts)
                    {
                        var target = Blank(host);
                        if (!Fits(target, rune.ID))
                            continue;

                        fits = true;
                        Etch(target, rune.ID);
                        Assert.That(Sys<CFWeaponSystem>().PropertyRunes(target).Any(on => on.ID == rune.ID), $"{rune.ID} does nothing on {host}");
                        Assert.That(Fits(target, rune.ID), Is.False, $"{rune.ID} twice on {host}");
                    }

                    Assert.That(fits, $"{rune.ID} goes on nothing");
                }
            });
        });
    }

    [Test]
    public async Task ARuneOnlyGoesWhereItIsMadeFor()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Fits(Blank("CFLongsword"), "Returning"), Is.False, "It cannot be thrown.");
                Assert.That(Fits(Blank("CFWarhammer"), "Wounding"), Is.False, "It does not cut.");
                Assert.That(Fits(Blank("CFLongsword"), "Deflecting"), Is.False, "It cannot parry.");
                Assert.That(Fits(Blank("CFLongsword"), "Slick"), Is.False);
                Assert.That(Fits(Blank("CFLeatherArmor"), "Fearsome"), Is.False);
                Assert.That(Fits(Blank("CFHalfPlate"), "Invisibility"), Is.False);
                Assert.That(Fits(Blank("CFLeatherArmor"), "Advancing"), Is.False);
                Assert.That(Fits(Blank("CFClothingCommonOutfit"), "Pontoon"), Is.False);
                Assert.That(Fits(Blank("CFLeatherArmor"), "Menacing"), Is.False);
                Assert.That(Fits(Blank("CFLongsword"), "FiligreeHearth"), Is.False);
                Assert.That(Fits(At("CFLeatherArmor"), "Slick"), Is.False, "No potency rune.");
            });
        });
    }

    [Test]
    public async Task AGreaterRuneTakesTheLessersPlace()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var armor = At("CFLeatherArmor");
            SEntMan.EnsureComponent<CFArmorRunesComponent>(armor).Potency = 1;
            Etch(armor, "Shadow");
            Assert.That(Fits(armor, "Slick"), Is.False, "The one slot is taken.");
            Etch(armor, "ShadowGreater");
            Assert.That(Get<CFArmorRunesComponent>(armor).Property, Is.EqualTo(new List<ProtoId<CFPropertyRunePrototype>> { "ShadowGreater" }));
            Assert.That(Fits(armor, "Shadow"), Is.False);
        });
    }

    [Test]
    public async Task ReinforcingStartsFromTheShieldsOwnNumbers()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var item = At("CFSteelShield");
            var shield = Get<CFShieldComponent>(item);
            var (hardness, hp, broken) = (shield.Hardness, shield.MaxHp, shield.BrokenThreshold);
            shield.Hp = hp - 5;
            Etch(item, "ReinforcingMinor");
            Assert.That(shield.Hardness, Is.EqualTo(Math.Min(hardness + 3, 8)));
            Assert.That(shield.MaxHp, Is.EqualTo(Math.Min(hp + 44, 64)));
            Assert.That(shield.BrokenThreshold, Is.EqualTo(Math.Min(broken + 22, 32)));
            Assert.That(shield.CurrentHp, Is.EqualTo(shield.MaxHp - 5), "It is as damaged as it was.");

            Etch(item, "ReinforcingModerate");
            Assert.That(shield.Hardness, Is.EqualTo(Math.Min(hardness + 3, 13)));
            Assert.That(shield.MaxHp, Is.EqualTo(Math.Min(hp + 64, 104)));
            Assert.That(Fits(item, "ReinforcingLesser"), Is.False);
            Assert.That(Fits(At("CFLongsword"), "ReinforcingMinor"), Is.False);
        });
    }

    [Test]
    public async Task GhostTouchFindsWhatHasNoBody()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var ghost = At("CFPropRuneFoe", 1);
            var bonuses = Sys<CFBonusSystem>();
            bonuses.AddSourcedResistance(ghost, "test", new CFActiveResistance { All = true, Amount = 5 });
            Assert.That(bonuses.ModifyDamage(ghost, "Slashing", 10, ghostTouch: true), Is.EqualTo(5), "It has a body.");
            SEntMan.EnsureComponent<CFTraitComponent>(ghost).Traits.Add("Incorporeal");
            Assert.That(bonuses.ModifyDamage(ghost, "Slashing", 10), Is.EqualTo(5));
            Assert.That(bonuses.ModifyDamage(ghost, "Slashing", 10, ghostTouch: true), Is.EqualTo(10));
            Assert.That(Sys<CFWeaponSystem>().GhostTouch(Armed("CFLongsword", "Astral")));
            Assert.That(Sys<CFWeaponSystem>().GhostTouch(At("CFLongsword")), Is.False);
        });
    }

    [Test]
    public async Task HitRunesWorkOnWhatTheyAreFor()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var foe = At("CFPropRuneFoe", 1);
            Strike(hero, foe, Armed("CFLongsword", "Vitalizing", "AcidVulnerability"), 5);
            Assert.That(Persists(foe, "Vitality"), Is.False, "It is alive.");
            Assert.That(Sys<CFBonusSystem>().ModifyDamage(foe, "Acid", 10), Is.EqualTo(15));

            SEntMan.EnsureComponent<CFTraitComponent>(foe).Traits.Add("Undead");
            Strike(hero, foe, Armed("CFLongsword", "Vitalizing", "Wounding"), 5);
            Assert.That(Persists(foe, "Vitality"));
            Assert.That(Sys<CFConditionSystem>().Value(foe, CFConditionKind.Enfeebled), Is.EqualTo(1));

            var other = At("CFPropRuneFoe", 1);
            Strike(hero, other, Armed("CFLongsword", "Fearsome", "Pacifying"), 5);
            Assert.That(Sys<CFConditionSystem>().Frightened(other), Is.EqualTo(1));
            Assert.That(Sys<CFBonusSystem>().Total(other, CFBonusStat.AttackRoll), Is.EqualTo(-2));

            // A long fight with everything else at once: none of it throws.
            var many = At("CFPropRuneFoe", 1);
            foreach (var rune in new[] { "Decaying", "Impactful", "Grievous", "Merciful", "Cunning", "BaneDragon", "Serrating" })
            {
                Strike(hero, many, Armed("CFLongsword", rune), 3);
            }
        });
    }

    [Test]
    public async Task BaneIsForOneKindOfCreature()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var foe = At("CFPropRuneFoe", 1);
            var sword = Armed("CFLongsword", "BaneDragon");
            int Average(int times)
            {
                var before = Hp(foe);
                Strike(hero, foe, sword, times);
                return before - Hp(foe);
            }

            var plain = Average(200);
            SEntMan.EnsureComponent<CFTraitComponent>(foe).Traits.Add("Dragon");
            // 7 more on average for each critical hit.
            Assert.That(Average(200) - plain, Is.GreaterThan(700));
        });
    }

    [Test]
    public async Task EarthbindingGroundsAFlyer()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var foe = At("CFPropRuneFoe", 1);
            SEntMan.EnsureComponent<CFTraitComponent>(foe).Traits.Add("Flying");
            Assert.That(Sys<CFCreatureFlightSystem>().CanFly(foe));
            Strike(hero, foe, Armed("CFLongsword", "Earthbinding"), 5);
            Assert.That(Sys<CFCreatureFlightSystem>().CanFly(foe), Is.False);
        });
    }

    [Test]
    public async Task AReturningSpearComesBackToTheHand()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        EntityUid hero = default, spear = default;
        await Server.WaitPost(() =>
        {
            hero = At("CFPropRuneHero");
            At("CFPropRuneFoe", 5);
            spear = Armed("CFSpear", "Returning");
            Hold(hero, spear);
            Sys<SharedCombatModeSystem>().SetInCombatMode(hero, true);
            Assert.That(Sys<HandsSystem>().ThrowHeldItem(hero, _map.Local(5, 0)));
            Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, spear), Is.False);
        });
        await Seconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, spear), "It flies back.");

            // Tossed to someone, it stays there.
            Sys<SharedCombatModeSystem>().SetInCombatMode(hero, false);
            Assert.That(Sys<HandsSystem>().ThrowHeldItem(hero, _map.Local(3, 0)));
        });
        await Seconds(4);
        await Server.WaitAssertion(() => Assert.That(Sys<SharedHandsSystem>().IsHolding(hero, spear), Is.False));
    }

    [Test]
    public async Task AShiftingWeaponKeepsItsRunesAndItsPrice()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var club = Armed("CFLongsword", "Shifting", "Wounding");
            Hold(hero, club);
            var worth = Sys<CFMerchantSystem>().Worth(club);
            var runes = Sys<CFRuneEffectSystem>();
            var shapes = runes.Shapes(club).Select(shape => shape.ID).ToList();
            Assert.That(shapes, Does.Contain("CFBastardSword"));
            Assert.That(shapes, Does.Not.Contain("CFGreatsword"), "It takes two hands.");
            Assert.That(shapes, Does.Not.Contain("CFSerpentDagger"), "That is a magic item of its own.");
            Assert.That(runes.TryShift(club, hero, "CFGreatsword"), Is.False);
            Assert.That(runes.TryShift(club, hero, "CFWarhammer"), Is.False, "The wounding rune would not work on it.");

            Assert.That(runes.TryShift(club, hero, "CFBastardSword"));
            Assert.That(Sys<SharedHandsSystem>().TryGetActiveItem(hero, out var held));
            Assert.That(Name(held.Value), Is.EqualTo("CFBastardSword"));
            Assert.That(Get<CFWeaponRunesComponent>(held.Value).Property, Has.Count.EqualTo(2));
            Assert.That(Get<CFWeaponRunesComponent>(held.Value).Potency, Is.EqualTo(2));
            Assert.That(Sys<CFMerchantSystem>().Worth(held.Value), Is.EqualTo(worth), "A better shape is worth no more.");

            // An action another rune lends is no reason to refuse.
            var other = At("CFPropRuneHero", 2);
            var sword = Armed("CFLongsword", "Shifting", "Extending");
            Hold(other, sword);
            Assert.That(Action(other, "CFActExtendWeapon").Owner.IsValid());
            Assert.That(runes.TryShift(sword, other, "CFBastardSword"));
            Assert.That(Action(other, "CFActExtendWeapon").Owner.IsValid());
        });
    }

    [Test]
    public async Task AnAuthorizedWeaponHurtsAStranger()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var owner = At("CFPropRuneHero");
            var thief = At("CFPropRuneHero", 1);
            var sword = Blank("CFLongsword");
            Sys<CFRuneSystem>().Attach(sword, "CFRuneItemAuthorized", owner);
            Hold(owner, sword);
            Assert.That(Hp(owner), Is.EqualTo(5000));
            Assert.That(Sys<SharedHandsSystem>().TryDrop(owner, sword, checkActionBlocker: false));
            Hold(thief, sword);
            Assert.That(Hp(thief), Is.LessThan(5000));
            Assert.That(Persists(thief, "Bleed"));
        });
    }

    [Test]
    public async Task ArmorRunesWorkWhileWornAndEndWithTheArmor()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var bonuses = Sys<CFBonusSystem>();
            var armor = Armed("CFLeatherArmor", "ShadowGreater", "FireResistant");
            var shoes = Armed("CFClothingCommonShoes", "Pontoon");
            var outfit = Armed("CFClothingCommonOutfit", "Menacing");
            var stealth = bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Stealth");
            Wear(hero, outfit, "jumpsuit");
            Wear(hero, armor, "outerClothing");
            Wear(hero, shoes, "shoes");
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Stealth") - stealth, Is.EqualTo(2));
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Intimidation"), Is.EqualTo(1));
            Assert.That(bonuses.ModifyDamage(hero, "Fire", 10), Is.EqualTo(5));
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearWaterWalking);

            Assert.That(Sys<InventorySystem>().TryUnequip(hero, "outerClothing", force: true));
            Assert.That(Sys<InventorySystem>().TryUnequip(hero, "shoes", force: true));
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Stealth"), Is.EqualTo(stealth));
            Assert.That(bonuses.ModifyDamage(hero, "Fire", 10), Is.EqualTo(10));
            Assert.That(Get<CFTerrainWalkerComponent>(hero).GearWaterWalking, Is.False);
        });
    }

    [Test]
    public async Task ARuneLeavesTheItemsOwnMagicAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var plate = At("CFTideplate");
            var swim = Get<CFWornMagicComponent>(plate).SwimBonus;
            Etch(plate, "Sunweave");
            Wear(hero, plate, "outerClothing");
            var walker = Get<CFTerrainWalkerComponent>(hero);
            Assert.That(walker.GearSwimBonus, Is.EqualTo(swim));
            Assert.That(walker.GearWaterBreathing);
            Assert.That(walker.GearWaterWalking);
            Assert.That(Sys<CFBonusSystem>().Total(hero, CFBonusStat.Perception), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ArmorAnswersItsWearersEnemies()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            Wear(hero, Armed("CFLeatherArmor", "SwallowSpike", "Unnerving"), "outerClothing");
            var conditions = Sys<CFConditionSystem>();
            var options = Get<CFCombatOptionsComponent>(hero);

            // Three grabs, a reaction for each: +14 against AC 10 only misses on a natural 1.
            var foe = At("CFPropRuneFoe", 1);
            for (var i = 0; i < 3; i++)
            {
                SEntMan.EventBus.RaiseLocalEvent(hero, new CFTurnRefilledEvent());
                conditions.ApplyGrabbed(hero, foe);
                conditions.ReleaseGrab(hero);
            }

            Assert.That(Hp(foe), Is.LessThan(100000));
            Assert.That(CFReactions.CanSpend(options, CFReactions.Granted), Is.False);

            Get<CFCombatantComponent>(foe).PrintedAttack = 100;
            Sys<CFStrikeSystem>().PerformStrike(foe, hero, Sys<CFStrikeSystem>().UnarmedStats(foe), foe, melee: true, countMap: false, fixedMap: 0);
            Assert.That(conditions.CircumstanceAttackPenalty(foe, hero), Is.EqualTo(-1));
        });
    }

    [Test]
    public async Task AnExtendedWeaponStrikesFromAfar()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var foe = At("CFPropRuneFoe", 6);
            var sword = Armed("CFLongsword", "Extending", "Serrating");
            Hold(hero, sword);
            var stamina = Get<CFActionPoolComponent>(hero).Stamina;
            var action = Action(hero, "CFActExtendWeapon");
            for (var i = 0; i < 5 && Hp(foe) == 100000; i++)
            {
                Get<CFActionPoolComponent>(hero).Stamina = stamina;
                Sys<SharedActionsSystem>().PerformAction(hero, action, new CFActivityTargetEvent { Target = foe });
            }

            Assert.That(Hp(foe), Is.LessThan(100000));
            Assert.That(Get<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(stamina - 2));

            Get<CFActionPoolComponent>(hero).Stamina = stamina;
            Sys<SharedActionsSystem>().PerformAction(hero, Action(hero, "CFActSpinShards"));
            Assert.That(SEntMan.HasComponent<CFSpinningShardsComponent>(sword));

            // Let go of, the weapon takes its actions along.
            Assert.That(Sys<SharedHandsSystem>().TryDrop(hero, sword, checkActionBlocker: false));
            Assert.That(Sys<SharedActionsSystem>().GetActions(hero).Any(a => Name(a) == "CFActExtendWeapon"), Is.False);
        });
    }

    [Test]
    public async Task ASwarmOfBladesFillsACone()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid foe = default;
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            foe = At("CFPropRuneFoe", 3);
            var spear = Armed("CFSpear", "Swarming");
            Hold(hero, spear);
            Assert.That(Sys<CFBreathWeaponSystem>().TryBreathe(hero, Action(hero, "CFActSwarmOfBlades"), Sys<SharedTransformSystem>().ToMapCoordinates(_map.Local(3, 0))));
        });
        await Seconds(2);
        await Server.WaitAssertion(() => Assert.That(Hp(foe), Is.LessThan(100000)));
    }

    [Test]
    public async Task AFiligreeWorksInTheHandAndOnTheBelt()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = At("CFPropRuneHero");
            var bonuses = Sys<CFBonusSystem>();
            var dagger = At("CFClanDagger");
            Etch(dagger, "FiligreeHearth");
            Hold(hero, dagger);
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Diplomacy"), Is.EqualTo(1));
            Get<CFCombatantComponent>(hero).CurrentHp = 100;
            Sys<SharedActionsSystem>().PerformAction(hero, Action(hero, "CFActHearthFiligree"));
            Assert.That(Hp(hero), Is.InRange(103, 130));

            Assert.That(Sys<SharedHandsSystem>().TryDrop(hero, dagger, checkActionBlocker: false));
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Diplomacy"), Is.Zero);
            Wear(hero, dagger, "belt");
            Assert.That(bonuses.Total(hero, CFBonusStat.SkillChecks, skill: "Diplomacy"), Is.EqualTo(1));
            Assert.That(Sys<SharedActionsSystem>().GetActions(hero).Any(a => Name(a) == "CFActHearthFiligree"));
        });
    }

    [Test]
    public async Task AnUnknownRuneMakesAnotherKindOfItem()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var identify = Sys<CFIdentifySystem>();
            var shoes = At("CFClothingCommonShoes");
            var plain = identify.KindOf(shoes);
            var easy = identify.Dc(shoes);
            Assert.That(Sys<CFMagicSenseSystem>().IsMagical(shoes), Is.False);
            Etch(shoes, "Pontoon");
            Assert.That(identify.KindOf(shoes), Is.Not.EqualTo(plain));
            Assert.That(identify.Dc(shoes), Is.GreaterThan(easy));
            Assert.That(Sys<CFMagicSenseSystem>().IsMagical(shoes));
        });
    }
}
