using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFPoisonWeaponTest : GameTest
{
    private static readonly ProtoId<CFFeatPrototype> Feat = "CFPoisonWeapon";

    public override PoolSettings PoolSettings => new() { Connected = false };

    private (EntityUid Hero, EntityUid Weapon, EntityUid Action) Rogue(CFDevMap map)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero).Level = 4;
        SEntMan.EnsureComponent<CFActionPoolComponent>(hero).Stamina = 3;
        var weapon = SEntMan.SpawnAttachedTo("CFDagger", map.Local(0, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, weapon, checkActionBlocker: false));
        var feat = Server.ProtoMan.Index(Feat);
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(hero, feat);
        var action = SEntMan.System<SharedActionsSystem>().GetActions(hero)
            .Single(a => SEntMan.HasComponent<CFPoisonWeaponActionComponent>(a.Owner));
        return (hero, weapon, action.Owner);
    }

    private void Use(EntityUid hero, EntityUid action, byte mode)
    {
        SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = mode;
        var actions = SEntMan.System<SharedActionsSystem>();
        actions.PerformAction(hero, actions.GetActions(hero).Single(a => a.Owner == action), new CFActivityInstantEvent());
    }

    [Test]
    public async Task DrawingFromAPocketAndCoatingCostsOneActionAndNoDailyDose()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        EntityUid dose = default;
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Rogue(map);
            dose = SEntMan.SpawnAttachedTo("CFGiantCentipedeVenom", map.Local(0, 0));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(hero, dose, "pocket1", silent: true, force: true));
            Use(hero, action, 2);
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(2));
            Assert.That(SEntMan.GetComponent<CFWeaponCoatingComponent>(weapon).Affliction.Id, Is.EqualTo("GiantCentipedeVenom"));
            Assert.That(SEntMan.GetComponent<CFPoisonWeaponActionComponent>(action).Coated, Is.Empty);
        });
        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(dose)));
    }

    [Test]
    public async Task SimplePoisonIgnoresSavingThrows()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Rogue(map);
            var foe = SEntMan.SpawnAttachedTo("CFTrainingDummy", map.Local(1, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            combat.PrintedFortitude = 100;
            var before = combat.CurrentHp;
            Use(hero, action, 1);
            Assert.That(SEntMan.GetComponent<CFPoisonWeaponActionComponent>(action).Coated, Has.Count.EqualTo(1));
            var hit = new CFStrikeResolvedEvent(hero, foe, CFDegree.Success, 1, true, "Piercing");
            SEntMan.EventBus.RaiseLocalEvent(weapon, ref hit);
            Assert.That(before - combat.CurrentHp, Is.InRange(1, 4));
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.False);
        });
    }

    [Test]
    public async Task ReserveMatchesLevelAndRestExpiresUnusedCoatings()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Rogue(map);
            var reserve = SEntMan.GetComponent<CFPoisonWeaponActionComponent>(action);
            for (var i = 0; i < 4; i++)
            {
                var use = new CFActivityInstantEvent { Performer = hero };
                SEntMan.EventBus.RaiseLocalEvent(action, use);
                Assert.That(use.Handled);
                if (i < 3)
                    SEntMan.RemoveComponent<CFWeaponCoatingComponent>(weapon);
            }
            Assert.That(reserve.Coated, Has.Count.EqualTo(4));
            var fresh = SEntMan.SpawnAttachedTo("CFDagger", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(hero, weapon));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, fresh, checkActionBlocker: false));
            var extra = new CFActivityInstantEvent { Performer = hero };
            SEntMan.EventBus.RaiseLocalEvent(action, extra);
            Assert.That(extra.Handled, Is.False);
            SEntMan.System<CFDailyUseSystem>().Restore(hero);
            Assert.That(reserve.Coated, Is.Empty);
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.False);
        });
    }
}
