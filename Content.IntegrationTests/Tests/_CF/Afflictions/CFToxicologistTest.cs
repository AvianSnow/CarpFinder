using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Afflictions;

[TestFixture]
public sealed class CFToxicologistTest : GameTest
{
    private static readonly ProtoId<CFClassChoicePrototype> Field = "FieldToxicologist";

    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    private (EntityUid Hero, EntityUid Weapon, EntityUid Action) Toxicologist(CFDevMap map, int level)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(hero).Level = level;
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(hero);
        SEntMan.EnsureComponent<CFActionPoolComponent>(hero).Stamina = 3;
        var features = SEntMan.System<CFCharacterFeatureSystem>();
        features.GrantAction(hero, "CFActQuickAlchemy");
        var field = Server.ProtoMan.Index(Field);
        features.ApplyClassChoice(hero, field, level);
        SEntMan.System<CFQuickAlchemySystem>().Refill(hero);
        var weapon = SEntMan.SpawnAttachedTo("CFDagger", map.Local(0, 0));
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, weapon, checkActionBlocker: false));
        var actions = SEntMan.System<SharedActionsSystem>();
        var coat = actions.GetActions(hero).Single(a => SEntMan.HasComponent<CFToxicologistCoatActionComponent>(a.Owner));
        return (hero, weapon, coat.Owner);
    }

    private void Use(EntityUid hero, EntityUid action, byte mode)
    {
        SEntMan.GetComponent<CFModeChoiceComponent>(action).Chosen = mode;
        var actions = SEntMan.System<SharedActionsSystem>();
        actions.PerformAction(hero, actions.GetActions(hero).Single(a => a.Owner == action), new CFActivityInstantEvent());
    }

    [TestCase(1, 1)]
    [TestCase(4, 2)]
    public async Task FreeVialScalesAndUsesAcidAgainstImmunity(int level, int dice)
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Toxicologist(map, level);
            var quick = SEntMan.System<CFQuickAlchemySystem>();
            var before = quick.Vials(hero);
            Use(hero, action, 3);
            var coating = SEntMan.GetComponent<CFWeaponCoatingComponent>(weapon);
            Assert.That(coating.VialDice, Is.EqualTo(dice));
            Assert.That(quick.Vials(hero), Is.EqualTo(before));
            Assert.That(SEntMan.GetComponent<CFActionPoolComponent>(hero).Stamina, Is.EqualTo(2));
            var foe = SEntMan.SpawnAttachedTo("CFMobJuvenileHornedDragon", map.Local(1, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(foe);
            var hp = combat.CurrentHp;
            var hit = new CFStrikeResolvedEvent(hero, foe, CFDegree.Success, 1, true, "Piercing");
            SEntMan.EventBus.RaiseLocalEvent(weapon, ref hit);
            Assert.That(hp - combat.CurrentHp, Is.InRange(dice, 6 * dice));
            Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(weapon), Is.False);
        });
    }

    [Test]
    public async Task InfusedVenomUsesAChargeAndPersistsOnTheOriginalCase()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Toxicologist(map, 5);
            var quick = SEntMan.System<CFQuickAlchemySystem>();
            var before = quick.Vials(hero);
            Use(hero, action, 2);
            var coating = SEntMan.GetComponent<CFWeaponCoatingComponent>(weapon);
            Assert.That(coating.InfusedDc, Is.GreaterThan(0));
            Assert.That(quick.Vials(hero), Is.EqualTo(before - 1));
            var foe = SEntMan.SpawnAttachedTo("CFMobJuvenileHornedDragon", map.Local(1, 0));
            SEntMan.GetComponent<CFCombatantComponent>(foe).PrintedFortitude = -100;
            var hit = new CFStrikeResolvedEvent(hero, foe, CFDegree.Success, 1, true, "Piercing");
            SEntMan.EventBus.RaiseLocalEvent(weapon, ref hit);
            var venom = SEntMan.GetComponent<CFAfflictionsComponent>(foe).Active.Single();
            Assert.That(venom.Acid);
            Assert.That(venom.InfusedDc, Is.EqualTo(coating.InfusedDc));
        });
    }

    [Test]
    public async Task AQuickCoatingExpiresWithoutAStrike()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid item = default;
        await Server.WaitAssertion(() =>
        {
            var (hero, weapon, action) = Toxicologist(map, 1);
            item = weapon;
            Use(hero, action, 3);
            var coating = SEntMan.GetComponent<CFWeaponCoatingComponent>(weapon);
            Assert.That(coating.Expires, Is.GreaterThan(TimeSpan.Zero));
            coating.Expires = TimeSpan.FromTicks(1);
        });
        await Server.WaitRunTicks(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<CFWeaponCoatingComponent>(item), Is.False));
    }
}
