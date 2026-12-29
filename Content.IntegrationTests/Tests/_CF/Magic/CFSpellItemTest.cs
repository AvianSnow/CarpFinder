#nullable enable

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Items;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Spells;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Magic;

/// <summary>Wands, staves and cantrip decks: who may cast from one, what it costs the item, and what a rest gives back.</summary>
[TestFixture]
[TestOf(typeof(CFSpellItemSystem))]
public sealed class CFSpellItemTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 5, 2);

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFSpellItemTestCaster
  components:
  - type: CFCombatant
    level: 5
    maxHp: 100
    currentHp: 40
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  - type: CFCombatOptions
  - type: CFActionPool

# Fails every save as badly as can be.
- type: entity
  parent: CFMobBoar
  id: CFSpellItemTestVictim
  components:
  - type: CFCombatant
    level: 1
    armorClass: 1
    maxHp: 900
    currentHp: 900
    thinkingTimer: 0
    printedFortitude: -60
    printedReflex: -60
    printedWill: -60

- type: entity
  parent: CFBaseWand
  id: CFSpellItemTestWand
  components:
  - type: CFSpellItem
    spells:
    - { action: CFHeal, rank: 2 }
    - { action: CFFireball, rank: 3 }

- type: entity
  parent: CFBaseMagicStaff
  id: CFSpellItemTestStaff
  components:
  - type: CFSpellItem
    spells:
    - action: CFStabilize
    - { action: CFHeal, rank: 1 }
    - { action: CFHeal, rank: 2 }
    - { action: CFHeal, rank: 4 }
";

    private CFDevMap _map = default!;

    private CFSpellSystem Spells => SEntMan.System<CFSpellSystem>();
    private CFSpellItemServerSystem Items => SEntMan.System<CFSpellItemServerSystem>();

    private async Task Load(bool clear = false)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: clear);
        await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().SetPaused(_map.MapId, false));
    }

    private EntityUid Put(string prototype, int x = 0)
    {
        return SEntMan.SpawnAttachedTo(prototype, _map.Local(x, 0));
    }

    private EntityUid Caster(CFSpellTradition tradition = CFSpellTradition.Divine, bool prepared = true, int x = 0)
    {
        var mob = Put("CFSpellItemTestCaster", x);
        var books = SEntMan.System<CFSpellbookSystem>();
        books.AddEntry(mob, "class:Cleric", tradition, CFAbility.Wisdom, prepared);
        books.SetSlots(mob, "class:Cleric", new List<int> { 2, 2, 2 });
        return mob;
    }

    private void Hold(EntityUid mob, EntityUid item)
    {
        Assert.That(SEntMan.System<SharedHandsSystem>().TryForcePickupAnyHand(mob, item, checkActionBlocker: false));
    }

    private Entity<CFSpellComponent> Lent(EntityUid mob, string action, int rank = -1)
    {
        foreach (var uid in SEntMan.System<SharedActionsSystem>().GetActions(mob))
        {
            if (SEntMan.TryGetComponent(uid, out CFItemSpellComponent? lent)
                && SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == action
                && (rank < 0 || lent.Rank == rank))
            {
                return (uid, SEntMan.GetComponent<CFSpellComponent>(uid));
            }
        }

        Assert.Fail($"No {action} is lent.");
        return default;
    }

    private bool Knows(EntityUid mob, string action, bool lent)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(mob)
            .Any(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action
                      && SEntMan.HasComponent<CFItemSpellComponent>(a) == lent);
    }

    [Test]
    public async Task AWandCastsOnceADayAtItsOwnRankAndTakesNoSlot()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var wand = Put("CFSpellItemTestWand");
            Hold(mob, wand);
            var heal = Lent(mob, "CFHeal");
            Assert.That(heal.Comp.Entry, Is.EqualTo("class:Cleric"));
            Assert.That(Spells.HasSlot(mob, heal));

            // A client can ask for any rank it likes.
            heal.Comp.ChosenRank = 9;
            Assert.That(Spells.TrySpend(mob, heal));
            var context = new CFEffectContextEvent(mob);
            SEntMan.EventBus.RaiseLocalEvent(heal, ref context);
            Assert.That(context.Rank, Is.EqualTo(2));
            Assert.That(CFCastingEntries.For(SEntMan, mob)!.Expended.Sum(), Is.EqualTo(0));

            Assert.That(Spells.HasSlot(mob, heal), Is.False);
            Assert.That(Spells.TrySpend(mob, heal), Is.False);

            // Handing it over does not make it ready again.
            var friend = Caster(x: 1);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(mob, wand, checkActionBlocker: false));
            Assert.That(Knows(mob, "CFHeal", true), Is.False, "A wand put down lends nothing.");
            Hold(friend, wand);
            Assert.That(Spells.HasSlot(friend, Lent(friend, "CFHeal")), Is.False);

            Items.Rest(friend);
            Assert.That(Spells.HasSlot(friend, Lent(friend, "CFHeal")));

            // Nor does passing it round the beds.
            Assert.That(Spells.TrySpend(friend, Lent(friend, "CFHeal")));
            Items.Rest(friend);
            Assert.That(Spells.HasSlot(friend, Lent(friend, "CFHeal")), Is.False);
        });
    }

    [Test]
    public async Task CastingFromTheHudSpendsTheWandAndWorks()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster(CFSpellTradition.Primal);
            var wand = Put("CFWandOfTailwind");
            Hold(mob, wand);
            var actions = SEntMan.System<SharedActionsSystem>();
            var spell = Lent(mob, "CFTailwind").Owner;
            actions.PerformAction(mob, actions.GetActions(mob).Single(a => a.Owner == spell));
            Assert.That(SEntMan.System<CFBonusSystem>().Total(mob, CFBonusStat.Speed), Is.EqualTo(10));
            Assert.That(SEntMan.GetComponent<CFWandComponent>(wand).Used);
        });
    }

    [Test]
    public async Task AWandNeedsTheSpellOnItsHoldersList()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var cleric = Caster();
            Hold(cleric, Put("CFSpellItemTestWand"));
            Assert.That(Spells.HasSlot(cleric, Lent(cleric, "CFHeal")));
            Assert.That(Spells.HasSlot(cleric, Lent(cleric, "CFFireball")), Is.False);

            var fighter = Put("CFSpellItemTestCaster", 1);
            Hold(fighter, Put("CFSpellItemTestWand"));
            Assert.That(Spells.TrySpend(fighter, Lent(fighter, "CFHeal")), Is.False);
        });
    }

    [TestCase(CFSpellItemSystem.OverchargeDc, false)]
    [TestCase(CFSpellItemSystem.OverchargeDc - 1, true)]
    public async Task OverchargingBreaksOrBurnsOutAWand(int roll, bool gone)
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var wand = Put("CFSpellItemTestWand");
            var comp = SEntMan.GetComponent<CFWandComponent>(wand);
            Hold(mob, wand);
            var heal = Lent(mob, "CFHeal");

            Items.SetArmed(mob, (wand, comp), true);
            Assert.That(comp.Armed, Is.False, "A wand that is still ready cannot be overcharged.");
            Assert.That(Spells.TrySpend(mob, heal));
            Items.SetArmed(mob, (wand, comp), true);
            Assert.That(Spells.HasSlot(mob, heal));

            SEntMan.System<CFSpellItemSystem>().Overcharge(mob, (wand, comp), roll);
            Assert.That(Spells.HasSlot(mob, heal), Is.False);
            Assert.That(SEntMan.HasComponent<CFSpentSpellItemComponent>(wand), Is.EqualTo(gone));
            Assert.That(comp.Broken);

            // A rest does not mend it. Mending does, and then it takes a rest.
            Items.Rest(mob);
            Assert.That(Spells.HasSlot(mob, heal), Is.False);
            Items.Mend((wand, comp), CFDegree.Success);
            Assert.That(Spells.HasSlot(mob, heal), Is.EqualTo(!gone));
        });
    }

    [Test]
    public async Task AStaffHasChargesForWhoeverPreparedIt()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var staff = Put("CFSpellItemTestStaff");
            var comp = SEntMan.GetComponent<CFStaffComponent>(staff);
            Hold(mob, staff);
            Assert.That(Spells.HasSlot(mob, Lent(mob, "CFHeal", 1)), Is.False, "Nobody has prepared it.");

            Items.Rest(mob);
            Assert.That(comp.Charges, Is.EqualTo(3), "The rank of the highest slot.");
            Assert.That(Spells.HasSlot(mob, Lent(mob, "CFHeal", 4)), Is.False, "Too high a rank to cast.");
            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFStabilize")));
            Assert.That(comp.Charges, Is.EqualTo(3), "A cantrip is free.");
            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFHeal", 2)));
            Assert.That(comp.Charges, Is.EqualTo(1));
            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFHeal", 2)), Is.False);
            Assert.That(CFCastingEntries.For(SEntMan, mob)!.Expended.Sum(), Is.EqualTo(0));

            // Another cannot cast from it, nor prepare it so soon.
            var friend = Caster(x: 1);
            SEntMan.System<SharedHandsSystem>().TryDrop(mob, staff, checkActionBlocker: false);
            Hold(friend, staff);
            Assert.That(Spells.HasSlot(friend, Lent(friend, "CFHeal", 1)), Is.False);
            Items.Rest(friend);
            Assert.That(comp.Preparer, Is.EqualTo(mob));
        });
    }

    [Test]
    public async Task APreparedCasterCanGiveASlotForChargesOnce()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var entry = CFCastingEntries.For(SEntMan, mob)!;
            entry.PreparedSlots.Add(new CFPreparedSlot("Bless", 2));
            entry.PreparedSlots.Add(new CFPreparedSlot("Bless", 2));
            var staff = Put("CFSpellItemTestStaff");
            var comp = SEntMan.GetComponent<CFStaffComponent>(staff);
            Hold(mob, staff);
            Items.Rest(mob);
            Assert.That(Items.TryGiveSlot(mob, (staff, comp), 2));
            Assert.That(comp.Charges, Is.EqualTo(5));
            Assert.That(entry.PreparedSlots.Count(slot => slot.Spent), Is.EqualTo(1));
            Assert.That(Items.TryGiveSlot(mob, (staff, comp), 2), Is.False);
        });
    }

    [Test]
    public async Task ASpontaneousCasterPaysOneChargeAndASlotWhenChargesRunShort()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster(prepared: false);
            var staff = Put("CFSpellItemTestStaff");
            var comp = SEntMan.GetComponent<CFStaffComponent>(staff);
            Hold(mob, staff);
            Items.Rest(mob);
            comp.Charges = 1;
            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFHeal", 2)));
            Assert.That(comp.Charges, Is.EqualTo(0));
            Assert.That(CFCastingEntries.For(SEntMan, mob)!.Expended[2], Is.EqualTo(1));
            Assert.That(Spells.HasSlot(mob, Lent(mob, "CFHeal", 2)), Is.False);
        });
    }

    [Test]
    public async Task LearningASpellWhileAStaffLendsItStillGivesIt()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var staff = Put("CFSpellItemTestStaff");
            Hold(mob, staff);
            SEntMan.System<CFCharacterFeatureSystem>().GrantSpell(mob, "Heal", "class:Cleric");
            Assert.That(Knows(mob, "CFHeal", false));

            // And losing that way of casting leaves the staff's own spells alone.
            SEntMan.System<CFSpellbookSystem>().RemoveEntry(mob, "class:Cleric");
            Assert.That(Knows(mob, "CFHeal", false), Is.False);
            Assert.That(Knows(mob, "CFHeal", true));
        });
    }

    [Test]
    public async Task AnyoneCanUseACardAndADeckHasFive()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Put("CFSpellItemTestCaster");
            var deck = Put("CFCantripDeckIgnition");
            Hold(mob, deck);
            var card = Lent(mob, "CFIgnition");
            var args = SEntMan.System<CFEffectSystem>().BuildArgs(card, mob, null, null, SEntMan.GetComponent<CFCheckComponent>(card), out var stats);
            Assert.That(args.Rank, Is.EqualTo(1));
            Assert.That(stats.Dc, Is.EqualTo(15));
            for (var i = 0; i < 5; i++)
            {
                Assert.That(Spells.TrySpend(mob, card), $"card {i + 1}");
            }

            Assert.That(Spells.TrySpend(mob, card), Is.False);
            Assert.That(SEntMan.HasComponent<CFSpentSpellItemComponent>(deck));
        });
    }

    [Test]
    public async Task AStaffOfHealingAddsToHeal()
    {
        await Load();
        await Server.WaitAssertion(() =>
        {
            var mob = Caster();
            var bonuses = SEntMan.System<CFBonusSystem>();
            Hold(mob, Put("CFStaffOfHealingGreater"));
            Assert.That(bonuses.Total(mob, CFBonusStat.HealSpells), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ShardstormFiresAgainAndStopsWithTheWandPutDown()
    {
        await Load(true);
        EntityUid mob = default, victim = default, wand = default;
        var hp = 0;
        await Server.WaitAssertion(() =>
        {
            mob = Caster(CFSpellTradition.Arcane);
            victim = Put("CFSpellItemTestVictim", 3);
            SEntMan.RemoveComponent<Content.Server.CF.GOAP.CFGOAPComponent>(victim);
            wand = Put("CFWandOfShardstorm");
            Hold(mob, wand);
            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFForceBarrageShardstorm")));
        });
        await Pair.RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            hp = SEntMan.GetComponent<CFCombatantComponent>(victim).CurrentHp;
            Assert.That(900 - hp, Is.InRange(2, 5), "One shard of 1d4+1.");
            SEntMan.System<SharedHandsSystem>().TryDrop(mob, wand, checkActionBlocker: false);
        });
        await Pair.RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(victim).CurrentHp, Is.EqualTo(hp));
            Assert.That(SEntMan.HasComponent<CFShardstormComponent>(mob), Is.False);
        });
    }

    [Test]
    public async Task ALimelightHoldsTheEyesOfThoseWhoLookOn()
    {
        await Load(true);
        await Server.WaitAssertion(() =>
        {
            var mob = Caster(CFSpellTradition.Arcane);
            var victim = Put("CFSpellItemTestVictim", 2);
            Hold(mob, Put("CFWandOfLegerdemain1"));
            var actions = SEntMan.System<SharedActionsSystem>();
            var bow = actions.GetActions(mob).First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActLimelight");

            var attempt = new ActionAttemptEvent(mob, null);
            SEntMan.EventBus.RaiseLocalEvent(bow, ref attempt);
            Assert.That(attempt.Cancelled, "Nothing has been cast from the wand.");

            Assert.That(Spells.TrySpend(mob, Lent(mob, "CFDizzyingColors")));
            actions.PerformAction(mob, bow);
            Assert.That(SEntMan.HasComponent<CFLimelightComponent>(mob));
            Assert.That(SEntMan.System<CFConditionSystem>().Has(victim, CFConditionKind.Fascinated));
        });
    }

    [Test]
    public async Task HopelessNightIsDarkAndFrightens()
    {
        await Load(true);
        EntityUid mob = default, victim = default;
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CFCVars.LightRules, true);
            mob = Caster(CFSpellTradition.Arcane);
            victim = Put("CFSpellItemTestVictim", 2);
            SEntMan.RemoveComponent<Content.Server.CF.GOAP.CFGOAPComponent>(victim);
            Hold(mob, Put("CFWandOfHopelessNight2"));
            var dark = Lent(mob, "CFDarknessHopeless20");
            Assert.That(Spells.TrySpend(mob, dark));
            var transform = SEntMan.System<SharedTransformSystem>();
            SEntMan.System<CFEffectSystem>().ResolveArea(dark, mob, transform.GetMapCoordinates(victim));

            var light = SEntMan.System<CFLightSystem>();
            Assert.That(light.LevelAt(victim), Is.EqualTo(CFLightLevel.Darkness));
            Assert.That(light.Obscured(victim, mob), Is.EqualTo(CFObscured.Hidden));
        });
        await Pair.RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(victim).Frightened, Is.GreaterThan(0));
            Assert.That(CompFrightened(mob), Is.EqualTo(0), "Its own caster is not afraid of it.");
        });
    }

    private int CompFrightened(EntityUid uid)
    {
        return SEntMan.TryGetComponent(uid, out CFConditionComponent? cond) ? cond.Frightened : 0;
    }

    [Test]
    public async Task TeemingGhostsWorsenAFear()
    {
        await Load(true);
        await Server.WaitAssertion(() =>
        {
            var mob = Caster(CFSpellTradition.Occult);
            var victim = Put("CFSpellItemTestVictim", 2);
            Hold(mob, Put("CFWandOfTeemingGhosts2"));
            var spell = Lent(mob, "CFFalseVitality");
            Assert.That(Spells.TrySpend(mob, spell));
            SEntMan.System<CFEffectSystem>().ResolveTarget(spell, mob, mob);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
            Assert.That(combat.TemporaryHp, Is.EqualTo(10));

            var actions = SEntMan.System<SharedActionsSystem>();
            var loose = actions.GetActions(mob).First(a => SEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "CFActLooseGhosts");
            var conditions = SEntMan.System<CFConditionSystem>();
            conditions.ApplyCondition(victim, CFConditionKind.Frightened, 1, 6f, mob, 15);
            actions.PerformAction(mob, loose, new CFActivityTargetEvent { Target = victim });
            Assert.That(SEntMan.GetComponent<CFConditionComponent>(victim).Frightened, Is.EqualTo(2));
            Assert.That(combat.TemporaryHp, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task SmolderingFireballsBurnOn()
    {
        await Load(true);
        await Server.WaitAssertion(() =>
        {
            var mob = Caster(CFSpellTradition.Arcane);
            var victim = Put("CFSpellItemTestVictim", 3);
            Hold(mob, Put("CFWandOfSmolderingFireballs"));
            SEntMan.System<CFEffectSystem>().ResolveTarget(Lent(mob, "CFFireballSmoldering"), mob, victim);
            var burning = SEntMan.GetComponent<CFPersistentDamageComponent>(victim).Entries;
            Assert.That(burning.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EveryItemHasItsSpellsItsPriceAndItsArt()
    {
        var problems = new List<string>();
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var loot = SEntMan.System<EntityTableSystem>()
                .ListSpawns(SProtoMan.Index<EntityTablePrototype>("CFLootMagicItems").Table)
                .Select(entry => entry.spawn.Id)
                .ToHashSet();
            foreach (var item in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (item.Abstract || item.ID.Contains("Test") || !item.TryComp<CFSpellItemComponent>(out var spells, factory))
                    continue;

                count++;
                if (!item.TryComp<CFItemPriceComponent>(out var price, factory) || price.Copper < 500)
                    problems.Add($"{item.ID} has no price");
                if (!item.TryComp<CFItemComponent>(out var level, factory) || level.Level is < 1 or > 10)
                    problems.Add($"{item.ID} has no level from 1 to 10");
                if (!loot.Contains(item.ID))
                    problems.Add($"{item.ID} is in no treasure");
                if (!item.HasComp<CFWandComponent>(factory) && !item.HasComp<CFStaffComponent>(factory) && !item.HasComp<CFSpellCardsComponent>(factory))
                    problems.Add($"{item.ID} pays with nothing");

                foreach (var action in spells.Actions.Where(action => !SProtoMan.HasIndex(action)))
                {
                    problems.Add($"{item.ID}: no {action}");
                }

                foreach (var spell in spells.Spells)
                {
                    if (!SProtoMan.TryIndex(spell.Action, out var action) || !action.TryComp<CFSpellComponent>(out var data, factory))
                        problems.Add($"{item.ID}: no {spell.Action}");
                    else if (!SProtoMan.TryIndex(data.Spell, out var proto))
                        problems.Add($"{item.ID}: no spell {data.Spell}");
                    else if (data.Rank > spell.Rank || data.Rank == 0 != (spell.Rank == 0) || spell.Rank > 0 && proto.Traditions.Count == 0)
                        problems.Add($"{item.ID}: {spell.Action} cannot be rank {spell.Rank}");
                }
            }
        });
        Assert.That(count, Is.GreaterThan(35));
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    [Test]
    public async Task EveryItemsIconExists()
    {
        var missing = new List<string>();
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            foreach (var item in Client.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (item.Abstract || !item.TryComp<CFSpellItemComponent>(out _, CEntMan.ComponentFactory))
                    continue;

                var uid = CEntMan.SpawnEntity(item.ID, Robust.Shared.Map.MapCoordinates.Nullspace);
                var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                if (!sprite.AllLayers.Any() || sprite.AllLayers.Any(layer => layer.ActualRsi is not { } rsi || !rsi.TryGetState(layer.RsiState, out _)))
                    missing.Add(item.ID);
                CEntMan.DeleteEntity(uid);
            }

            Assert.That(sprites, Is.Not.Null);
        });
        Assert.That(missing, Is.Empty);
    }
}
