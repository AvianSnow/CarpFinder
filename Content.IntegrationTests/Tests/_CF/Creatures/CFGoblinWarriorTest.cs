using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Combat;
using Content.Server.CF.GOAP;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.CCVar;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Creatures;

/// <summary>
/// The Goblin Warrior on the goblin body: its weapons, its armor, and that it fights with its GOAP brain. Numbers are compared
/// with its own YAML, so it can be rebalanced.
/// </summary>
[TestFixture]
[TestOf(typeof(CFStrikeSystem))]
public sealed class CFGoblinWarriorTest : GameTest
{
    private const string Commando = "CFGoblinCommando";
    private const string Melee = "CFMobGoblinWarriorMelee";
    private const string Ranged = "CFMobGoblinWarriorRanged";

    private static readonly Box2i Footprint = new(-1, -1, 6, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFGoblinWarriorTestHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 1
    maxHp: 1000
    currentHp: 1000
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Neutral
  - type: CFParty
    party: Adventurers
";

    private CFDevMap _map = default!;

    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private EntityUid Weapon(EntityUid mob)
    {
        return Hands.EnumerateHeld(mob).FirstOrDefault(held => SEntMan.HasComponent<CFWeaponComponent>(held));
    }

    private float Distance(EntityUid a, EntityUid b)
    {
        var transform = SEntMan.System<SharedTransformSystem>();
        return (transform.GetWorldPosition(a) - transform.GetWorldPosition(b)).Length();
    }

    private void Wake(params EntityUid[] mobs)
    {
        foreach (var mob in mobs)
        {
            SEntMan.System<SharedPhysicsSystem>().WakeBody(mob);
        }

        SEntMan.System<CFGOAPDriverSystem>().Wake(mobs[0]);
    }

    /// <summary>Runs NPCs for a while. Asserts go on the test thread after this, where a failure keeps its message.</summary>
    private async Task RunNpcs(int ticks)
    {
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() => config.SetCVar(CCVars.NPCEnabled, true));
        await Pair.RunTicksSync(ticks);
        await Server.WaitPost(() => config.SetCVar(CCVars.NPCEnabled, false));
    }

    [TestCase(Commando, false)]
    [TestCase(Melee, false)]
    [TestCase(Ranged, true)]
    public async Task ItsWeaponWorks(string id, bool ranged)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var hasWeapon = false;
        var hasStats = false;
        CFStrikeWeaponStats stats = default;
        int? printedAttack = null;
        int? printedDamage = null;
        var attack = 0;
        var damage = 0;
        await Server.WaitPost(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
            var weapon = Weapon(mob);
            hasWeapon = weapon.IsValid();
            if (!hasWeapon)
                return;

            hasStats = SEntMan.System<CFWeaponSystem>().TryStats(weapon, out stats);
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
            var abilities = SEntMan.GetComponent<CFAbilityScoreComponent>(mob);
            printedAttack = combat.PrintedAttack;
            printedDamage = combat.PrintedDamage;
            attack = CFMelee.AttackBonus(abilities, combat, stats, CFProficiencyRank.Trained);
            damage = CFMelee.DamageBonus(abilities, stats, combat);
        });

        Assert.That(hasWeapon, "It spawns holding a weapon.");
        Assert.That(hasStats, "Its weapon has Strike stats.");
        Assert.Multiple(() =>
        {
            Assert.That(stats.Ranged, Is.EqualTo(ranged));
            Assert.That(stats.DamageDice, Is.GreaterThan(0));
            if (!ranged && printedAttack != null)
                Assert.That(attack, Is.EqualTo(printedAttack), "A melee Strike uses the printed attack.");
            if (!ranged && printedDamage != null)
                Assert.That(damage, Is.EqualTo(printedDamage), "A melee Strike uses the printed damage.");
        });
    }

    [Test]
    public async Task TheDogslicerIsAGoblinBlade()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan.Index(new ProtoId<EntityPrototype>("CFDogslicer"));
            Assert.That(proto.TryComp<CFTraitComponent>(out var traits, SEntMan.ComponentFactory));
            Assert.That(traits!.Traits.Select(t => t.Id),
                Is.SupersetOf(new[] { "Agile", "Backstabber", "Finesse", "Goblin" }),
                "Goblin Weapon Familiarity finds it by the Goblin trait.");
        });
    }

    /// <summary>The printed AC already counts the leather armor, so wearing it must not change AC, Speed or skills.</summary>
    [TestCase(Melee)]
    [TestCase(Ranged)]
    public async Task ItWearsLeatherArmorThatThePrintedAcAlreadyCounts(string id)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
            var armor = SEntMan.System<CFArmorSystem>();
            var book = Server.ProtoMan.Index<EntityPrototype>(id);
            Assert.That(book.TryComp<CFCombatantComponent>(out var printed, SEntMan.ComponentFactory));

            Assert.Multiple(() =>
            {
                Assert.That(armor.TryGetWornArmor(mob, out _), "It wears its armor.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(mob).ArmorClass, Is.EqualTo(printed!.ArmorClass));
                Assert.That(armor.SpeedPenalty(mob), Is.Zero);
                Assert.That(armor.CheckPenalty(mob, "Acrobatics", CFAbility.Dexterity, false), Is.Zero);
            });
        });
    }

    /// <summary>The goblin body is a player species. Its bar is only 6 long, so nothing in the air may touch it.</summary>
    [Test]
    public async Task ItHoldsItsPostWithNobodyAround()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid mob = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() =>
        {
            config.SetCVar(CCVars.NPCEnabled, false);
            mob = SEntMan.SpawnAttachedTo(Melee, _map.Local(0, 0));
        });

        await Pair.RunTicksSync(1800);

        var hp = 0;
        var maxHp = -1;
        var dead = true;
        await Server.WaitPost(() =>
        {
            var combat = SEntMan.GetComponent<CFCombatantComponent>(mob);
            hp = combat.CurrentHp;
            maxHp = combat.MaxHp;
            dead = SEntMan.System<MobStateSystem>().IsDead(mob);
        });

        Assert.That(dead, Is.False);
        Assert.That(hp, Is.EqualTo(maxHp));
    }

    [TestCase(Melee, new[] { "Close", "Strike" })]
    [TestCase(Ranged, new[] { "Shoot" })]
    public async Task ItPlansForItsWeapon(string id, string[] plan)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
            SEntMan.SpawnAttachedTo("CFGoblinWarriorTestHero", _map.Local(4, 0));

            var goap = SEntMan.GetComponent<CFGOAPComponent>(mob);
            var system = SEntMan.System<CFGOAPSystem>();
            system.Start((mob, goap));
            system.Think((mob, goap));

            var chosen = new List<string>();
            foreach (var step in goap.Plan)
            {
                chosen.Add(step);
            }

            Assert.That(chosen, Is.EqualTo(plan));
        });
    }

    [Test]
    public async Task CommandoStepsOnceWhenAGoblinAllyStopsBesideIt()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid goblin = default;
        EntityUid ally = default;
        EntityUid hero = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitAssertion(() =>
        {
            config.SetCVar(CCVars.NPCEnabled, false);
            goblin = SEntMan.SpawnAttachedTo(Commando, _map.Local(1, 0));
            ally = SEntMan.SpawnAttachedTo(Melee, _map.Local(1, 2));
            hero = SEntMan.SpawnAttachedTo("CFGoblinWarriorTestHero", _map.Local(5, 0));
            var system = SEntMan.System<CFGoblinScuttleSystem>();
            var weapon = Weapon(goblin);
            var weapons = SEntMan.System<CFWeaponSystem>();
            Assert.That(weapons.ReachFeet(weapon), Is.EqualTo(10));
            Assert.That(weapons.Traits(weapon).Trip);
            Assert.That(system.TryScuttle(goblin, goblin), Is.False);
            Assert.That(system.TryScuttle(goblin, ally), Is.False, "The ally is still too far away.");
            Assert.That(system.TryScuttle(goblin, hero), Is.False);
            Assert.That(SEntMan.GetComponent<CFCombatOptionsComponent>(goblin).ReactionSpent, Is.Zero);

            var input = SEntMan.GetComponent<InputMoverComponent>(ally);
            input.HeldMoveButtons = MoveButtons.Down;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(ally, _map.Local(1, 1));
            input.HeldMoveButtons = MoveButtons.None;
            Assert.That(Distance(goblin, hero), Is.EqualTo(4f).Within(0.01f));
        });

        await Pair.RunTicksSync(12);
        await Server.WaitAssertion(() =>
        {
            var options = SEntMan.GetComponent<CFCombatOptionsComponent>(goblin);
            Assert.That(options.ReactionSpent, Is.EqualTo(CFReactions.Granted));
            Assert.That(Distance(goblin, hero), Is.EqualTo(3f).Within(0.1f));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(ally, _map.Local(2, 1));
            Assert.That(SEntMan.System<CFGoblinScuttleSystem>().TryScuttle(goblin, ally), Is.False);
        });
    }

    [TestCase(Melee)]
    [TestCase(Commando)]
    public async Task ItClosesAndCutsWithItsBlade(string id)
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid mob = default;
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo(id, _map.Local(0, 0));
            hero = SEntMan.SpawnAttachedTo("CFGoblinWarriorTestHero", _map.Local(4, 0));
            Wake(mob, hero);
        });

        await RunNpcs(900);

        var hp = 0;
        await Server.WaitPost(() => hp = SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp);
        Assert.That(hp, Is.LessThan(1000));
    }

    [Test]
    public async Task ItStandsBackAndShoots()
    {
        _map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid mob = default;
        EntityUid hero = default;
        var start = 0;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnAttachedTo(Ranged, _map.Local(0, 0));
            hero = SEntMan.SpawnAttachedTo("CFGoblinWarriorTestHero", _map.Local(5, 0));
            start = SEntMan.GetComponent<CFArrowSupplyComponent>(mob).Arrows;
            Wake(mob, hero);
        });

        await RunNpcs(450);

        var arrows = 0;
        var hp = 0;
        var distance = 0f;
        await Server.WaitPost(() =>
        {
            arrows = SEntMan.GetComponent<CFArrowSupplyComponent>(mob).Arrows;
            hp = SEntMan.GetComponent<CFCombatantComponent>(hero).CurrentHp;
            distance = Distance(mob, hero);
        });

        Assert.Multiple(() =>
        {
            Assert.That(arrows, Is.LessThan(start), "It has been shooting.");
            Assert.That(hp, Is.LessThan(1000));
            Assert.That(distance, Is.GreaterThan(3f), "It shot from where it stood.");
        });
    }
}
