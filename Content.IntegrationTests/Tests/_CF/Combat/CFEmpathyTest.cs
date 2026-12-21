using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Actions;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Party;
using Content.Shared.CF.Traits;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Combat;

[TestFixture]
public sealed class CFEmpathyTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 7, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private EntityUid Speaker(CFDevMap map, string feat)
    {
        var user = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
        SEntMan.EnsureComponent<CFCombatantComponent>(user);
        SEntMan.System<CFFactionSystem>().SetFaction(user, "Neutral");
        SEntMan.EnsureComponent<CFPartyComponent>(user).Party = "WildWalk";
        SEntMan.EnsureComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Charisma] = 100;
        SEntMan.System<CFCharacterFeatureSystem>().ApplyFeat(user, Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>(feat)));
        return user;
    }

    [TestCase(CFSize.Small, "Animal", "cf-disguise-cub")]
    [TestCase(CFSize.Medium, "Animal", "cf-disguise-bear")]
    [TestCase(CFSize.Large, "Beast", "cf-disguise-owlbear")]
    [TestCase(CFSize.Small, "Plant", "cf-disguise-sapling")]
    public async Task WolfInSheepsClothingOnlyFoolsIndividualWildObservers(CFSize size, string trait, string role)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker(map, "CFWolfinSheepsClothing");
            var combat = SEntMan.GetComponent<CFCombatantComponent>(user);
            combat.Size = size;
            var target = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            var other = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(2, 0));
            var ally = SEntMan.SpawnAttachedTo("MobHuman", map.Local(2, 1));
            SEntMan.EnsureComponent<CFPartyComponent>(ally).Party = "WildWalk";
            foreach (var creature in new[] { target, other })
            {
                var traits = SEntMan.GetComponent<CFTraitComponent>(creature).Traits;
                traits.Remove("Animal");
                traits.Add(trait);
            }

            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var tribes = SEntMan.System<CFGOAPTribeSystem>();
            Assert.That(system.ImpersonateWild(user, target), Is.False);
            SEntMan.EnsureComponent<CFPreparedDisguiseComponent>(user);
            SEntMan.GetComponent<CFGOAPComponent>(target).Target = user;
            SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString(role)).Act();

            Assert.That(combat.Size, Is.EqualTo(size));
            Assert.That(tribes.Ignores(target, user));
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(target).Target, Is.Null);
            Assert.That(tribes.Ignores(target, ally), Is.False);
            Assert.That(tribes.Ignores(other, user), Is.False);
            var hit = new CFDamagedEvent(user, 1);
            SEntMan.EventBus.RaiseLocalEvent(target, ref hit);
            Assert.That(tribes.Ignores(target, user), Is.False);
            Assert.That(system.ImpersonateWild(user, target), Is.False);
            Assert.That(system.ImpersonateWild(user, other));
            Assert.That(tribes.Ignores(other, user));
            SEntMan.RemoveComponent<CFPreparedDisguiseComponent>(user);
            Assert.That(tribes.Ignores(other, user), Is.False);
        });
    }

    [Test]
    public async Task WolfInSheepsClothingCannotChangeRolesOrFoolAPlayer()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker(map, "CFWolfinSheepsClothing");
            var target = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            var other = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(2, 0));
            var kit = SEntMan.EnsureComponent<CFPreparedDisguiseComponent>(user);
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(target);
            Assert.That(system.ImpersonateWild(user, target), Is.False);
            Assert.That(kit.Role, Is.Null);
            var beast = SEntMan.GetComponent<CFTraitComponent>(other).Traits;
            beast.Remove("Animal");
            beast.Add("Beast");
            SEntMan.GetComponent<CFCombatantComponent>(user).Size = CFSize.Small;
            Assert.That(system.ImpersonateWild(user, other), Is.False);
            SEntMan.GetComponent<CFCombatantComponent>(user).Size = CFSize.Medium;
            kit.Role = CFPreparedDisguiseComponent.Courier;
            Assert.That(system.ImpersonateWild(user, other), Is.False);
        });
    }

    [TestCase("CFAnimalEmpathy")]
    [TestCase("CFAnimalEmpathyRanger")]
    public async Task WildListenerAllowsOnlyOurPartyUntilHurt(string feat)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, boar = default, ally = default;
        await Server.WaitAssertion(() =>
        {
            user = Speaker(map, feat);
            boar = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            ally = SEntMan.SpawnAttachedTo("MobHuman", map.Local(2, 0));
            SEntMan.EnsureComponent<CFPartyComponent>(ally).Party = "WildWalk";
            SEntMan.GetComponent<CFGOAPComponent>(boar).Target = user;

            var talk = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(boar, user, typeof(InteractionVerb))
                .Single(v => v.Text == Loc.GetString("cf-empathy-talk"));
            talk.Act();
            Assert.That(SEntMan.System<CFGOAPTribeSystem>().Ignores(boar, user));
            Assert.That(SEntMan.GetComponent<CFGOAPComponent>(boar).Target, Is.Null);
            Assert.That(SEntMan.System<CFNpcAttitudeSystem>().StartEmpathy(user, boar), Is.False);
        });

        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            var tribes = SEntMan.System<CFGOAPTribeSystem>();
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var stranger = SEntMan.SpawnAttachedTo("MobHuman", map.Local(3, 0));
            Assert.That(SEntMan.System<CFFightSystem>().IsFighting(user), Is.False);
            Assert.That(system.Attitude(user, boar), Is.GreaterThanOrEqualTo(CFNpcAttitude.Friendly));
            Assert.That(tribes.Ignores(boar, user));
            Assert.That(tribes.Ignores(boar, ally));
            Assert.That(tribes.Ignores(boar, stranger), Is.False);
            var hit = new CFDamagedEvent(ally, 1);
            SEntMan.EventBus.RaiseLocalEvent(boar, ref hit);
            Assert.That(tribes.Ignores(boar, ally), Is.False);
            Assert.That(tribes.Ignores(boar, user), Is.False);
            Assert.That(system.Attitude(user, boar), Is.EqualTo(CFNpcAttitude.Hostile));
        });
    }

    [Test]
    public async Task ListenerWarnsWithoutGrantingTrapDetectionAndExcludesOwnedAnimals()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var user = Speaker(map, "CFAnimalEmpathy");
            var boar = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            var trap = SEntMan.SpawnAttachedTo("CFSpikeTrap", map.Local(5, 0));
            var hazard = SEntMan.GetComponent<CFHazardComponent>(trap);
            Assert.That(system.DangerHint(user, boar), Is.EqualTo("cf-empathy-hazard"));
            Assert.That(hazard.DetectedBy, Does.Not.Contain(user));
            hazard.Armed = false;
            Assert.That(system.DangerHint(user, boar), Is.EqualTo("cf-empathy-quiet"));
            var danger = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(3, 0));
            SEntMan.System<CFFactionSystem>().SetFaction(danger, "Monster");
            SEntMan.EnsureComponent<CFSensesComponent>(boar).Darkvision = true;
            Assert.That(system.DangerHint(user, boar), Is.EqualTo("cf-empathy-enemy"));
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(boar);
            Assert.That(system.StartEmpathy(user, boar), Is.False);
            SEntMan.RemoveComponent<CFPlayerCharacterComponent>(boar);
            SEntMan.EnsureComponent<CFCompanionComponent>(boar).Summoner = user;
            Assert.That(system.StartEmpathy(user, boar), Is.False);
        });
    }

    [Test]
    public async Task OnlyTheSpeakerCanAskAFriendlyWildAnimalToSearch()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, boar = default;
        await Server.WaitAssertion(() =>
        {
            user = Speaker(map, "CFAnimalEmpathyRanger");
            SEntMan.System<CFActionPoolSystem>().Ensure(user);
            SEntMan.GetComponent<CFAbilityScoreComponent>(user).AbilityModifiers[CFAbility.Wisdom] = 100;
            boar = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            SEntMan.System<CFGOAPDriverSystem>().Pause(boar);
            SEntMan.GetComponent<CFCombatantComponent>(boar).PrintedPerception = 100;
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartEmpathy(user, boar));
            Assert.That(system.AskToSeek(user, boar), Is.False);
        });
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            var other = Speaker(map, "CFAnimalEmpathy");
            var trap = SEntMan.SpawnAttachedTo("CFSpikeTrap", map.Local(3, 0));
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.AskToSeek(other, boar), Is.False);
            Assert.That(system.AskToSeek(user, boar));
            var hazard = SEntMan.GetComponent<CFHazardComponent>(trap);
            Assert.That(hazard.DetectedBy, Does.Contain(user));
            Assert.That(hazard.DetectedBy, Does.Not.Contain(other));
            SEntMan.GetComponent<CFWildListenerComponent>(boar).PeaceUntil = TimeSpan.Zero;
            Assert.That(system.AskToSeek(user, boar), Is.False);
            Assert.That(SEntMan.System<CFActionPoolSystem>().ReadyCount(user), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task PlantEmpathyChecksTheListenerAgainAtCompletion()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid user = default, plant = default;
        await Server.WaitAssertion(() =>
        {
            user = Speaker(map, "CFPlantEmpathy");
            plant = SEntMan.SpawnAttachedTo("CFMobBoar", map.Local(1, 0));
            SEntMan.System<CFGOAPDriverSystem>().Pause(plant);
            var system = SEntMan.System<CFNpcAttitudeSystem>();
            Assert.That(system.StartEmpathy(user, plant), Is.False);
            var traits = SEntMan.GetComponent<CFTraitComponent>(plant);
            traits.Traits.Remove("Animal");
            traits.Traits.Add("Plant");
            Assert.That(system.StartEmpathy(user, plant));
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(plant);
        });
        await RunSeconds(CFNpcAttitudeSystem.TalkSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            var listener = SEntMan.GetComponent<CFWildListenerComponent>(plant);
            Assert.That(listener.PeaceUntil, Is.EqualTo(TimeSpan.Zero));
            Assert.That(SEntMan.System<CFNpcAttitudeSystem>().Attitude(user, plant), Is.EqualTo(CFNpcAttitude.Indifferent));
        });
    }
}
