using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.Phylactery;
using Content.Server.Database;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Party;
using Content.Shared.CF.Phylactery;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Shop;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests.CF.Phylactery;

/// <summary>
/// A deposit banks XP and coins for the character's class, less the fee, and leaves a level 1 character like a new
/// one. A withdrawal gives it back to a character of that class only. What is banked decays by the day.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPhylacterySystem))]
public sealed class CFPhylacteryTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private static readonly DateTime Start = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    public override PoolSettings PoolSettings => new() { Connected = false };

    private CFDevMap _map = default!;

    private CFPhylacterySystem Phylacteries => SEntMan.System<CFPhylacterySystem>();
    private CFCharacterSpawnSystem Spawner => SEntMan.System<CFCharacterSpawnSystem>();
    private CFWalletSystem Wallets => SEntMan.System<CFWalletSystem>();
    private IServerDbManager Db => Server.ResolveDependency<IServerDbManager>();

    /// <summary>A level 1 character of a class, as a player's would be, with nothing in its pockets.</summary>
    private EntityUid Hero(string cls, int x = 1)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(x, 0));
        var build = new CFCharacterBuildData { Class = cls };
        Spawner.ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        return hero;
    }

    private Entity<CFPhylacteryComponent> Phylactery()
    {
        var uid = SEntMan.SpawnAttachedTo("CFPhylactery", _map.Local(0, 0));
        return new Entity<CFPhylacteryComponent>(uid, SEntMan.GetComponent<CFPhylacteryComponent>(uid));
    }

    /// <summary>The result of a request. The test database is synchronous, so it is already there.</summary>
    private static T Done<T>(Task<T> task)
    {
        Assert.That(task.IsCompleted, "The test database answers at once.");
#pragma warning disable RA0004
        return task.Result;
#pragma warning restore RA0004
    }

    /// <summary>The CarpFinder components on a body, by name.</summary>
    private List<string> OurComponents(EntityUid uid)
    {
        var names = new List<string>();
        foreach (var component in SEntMan.GetComponents(uid))
        {
            var space = component.GetType().Namespace ?? string.Empty;
            if (space.StartsWith("Content.Shared.CF", StringComparison.Ordinal)
                || space.StartsWith("Content.Server.CF", StringComparison.Ordinal))
            {
                names.Add(SEntMan.ComponentFactory.GetComponentName(component.GetType()));
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>The actions a body holds itself, by prototype.</summary>
    private List<string> OurActions(EntityUid uid)
    {
        var names = new List<string>();
        foreach (var action in SEntMan.System<SharedActionsSystem>().GetActions(uid))
        {
            if (action.Comp.Container == uid && SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype is { } prototype)
                names.Add(prototype.ID);
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    [TestCase("Fighter")]
    [TestCase("Wizard")]
    [TestCase("Cleric")]
    [TestCase("Barbarian")]
    public async Task ADepositBanksAndLeavesANewLevelOneCharacter(string cls)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());

        await Server.WaitAssertion(() =>
        {
            var phylactery = Phylactery();
            var fresh = Hero(cls, 2);
            var hero = Hero(cls);
            Spawner.GiveWallet(hero, 500);
            SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, 2500);

            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(combat.Level, Is.EqualTo(3));
            Assert.That(Phylacteries.TotalXp(hero), Is.EqualTo(2500));
            Assert.That(Wallets.Carried(hero), Is.EqualTo(500));

            var deposit = Phylacteries.Deposit(phylactery, hero, user, Start);
            Assert.That(deposit.IsCompleted, "The test database answers at once.");
            Assert.That(Done(deposit), Is.True);

            combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            var freshCombat = SEntMan.GetComponent<CFCombatantComponent>(fresh);
            var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
            Assert.Multiple(() =>
            {
                Assert.That(combat.Level, Is.EqualTo(1));
                Assert.That(xp.Xp, Is.EqualTo(0));
                Assert.That(Wallets.Carried(hero), Is.EqualTo(0), "Every coin went in.");
                Assert.That(Wallets.TryGetWallet(hero, out _), Is.True, "The wallet itself is gear, and stays.");
                Assert.That(combat.MaxHp, Is.EqualTo(freshCombat.MaxHp));
                Assert.That(combat.CurrentHp, Is.EqualTo(combat.MaxHp), "Unhurt before, so at the new maximum.");
                Assert.That(combat.ClassId, Is.EqualTo(cls));
                Assert.That(combat.SkillIncreases, Is.EquivalentTo(freshCombat.SkillIncreases));
                Assert.That(combat.TrainedSkills, Is.EquivalentTo(freshCombat.TrainedSkills));
                Assert.That(OurComponents(hero), Is.EqualTo(OurComponents(fresh)),
                    "It has what a new character of the build has, no more and no less.");
                Assert.That(OurActions(hero), Is.EqualTo(OurActions(fresh)));
            });

            var vaults = Done(Db.CFGetPhylacteryVaults(user.UserId, Start));
            Assert.That(vaults, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(vaults[0].ClassId, Is.EqualTo(cls));
                Assert.That(vaults[0].Xp, Is.EqualTo(2250), "2500 less a tenth.");
                Assert.That(vaults[0].Copper, Is.EqualTo(450), "500 less a tenth.");
            });

            // Levelling again works from the reset character.
            SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, 1000);
            Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task AWithdrawalGivesItBackToThatClassAlone()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());

        await Server.WaitAssertion(() =>
        {
            var phylactery = Phylactery();
            var fighter = Hero("Fighter");
            Spawner.GiveWallet(fighter, 1000);
            SEntMan.System<CFExperienceSystem>().AddXp(fighter, 400);
            Assert.That(Done(Phylacteries.Deposit(phylactery, fighter, user, Start)), Is.True);

            // The same player's Rogue finds nothing of the Fighter's.
            var rogue = Hero("Rogue", 2);
            Spawner.GiveWallet(rogue, 0);
            Assert.That(Done(Phylacteries.Withdraw(phylactery, rogue, user, Start)), Is.False);
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(rogue).Xp, Is.EqualTo(0));
            Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, Start)), Has.Count.EqualTo(1),
                "The Fighter's vault is untouched.");

            // Another player's Fighter finds nothing either.
            var stranger = new NetUserId(Guid.NewGuid());
            Assert.That(Done(Phylacteries.Withdraw(phylactery, fighter, stranger, Start)), Is.False);

            // A new Fighter of the same player takes it all, with no bonus and nothing shared.
            var heir = Hero("Fighter", 3);
            Spawner.GiveWallet(heir, 0);
            Assert.That(Done(Phylacteries.Withdraw(phylactery, heir, user, Start)), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(heir).Xp, Is.EqualTo(360));
                Assert.That(Wallets.Carried(heir), Is.EqualTo(900));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, Start)), Is.Empty);
            });

            // And only once.
            Assert.That(Done(Phylacteries.Withdraw(phylactery, heir, user, Start)), Is.False);
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(heir).Xp, Is.EqualTo(360));
        });
    }

    [Test]
    public async Task WhatIsBankedDecaysByTheDayUntilTheTimerIsRestored()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());

        await Server.WaitAssertion(() =>
        {
            var phylactery = Phylactery();
            var hero = Hero("Fighter");
            Spawner.GiveWallet(hero, 500);
            SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, 2500);
            Assert.That(Done(Phylacteries.Deposit(phylactery, hero, user, Start)), Is.True);

            // Two days and an hour later, 1% and then 2% are gone and the third day is an hour old.
            var later = Start + TimeSpan.FromHours(49);
            var vault = Done(Db.CFGetPhylacteryVaults(user.UserId, later)).Single();
            Assert.Multiple(() =>
            {
                Assert.That(vault.Xp, Is.EqualTo(2182));
                Assert.That(vault.Copper, Is.EqualTo(436));
                Assert.That(CFPhylacteryRules.NextPercent(vault.LastTimerResetUtc, vault.LastDecayProcessedUtc), Is.EqualTo(3));
                Assert.That(CFPhylacteryRules.UntilDecay(vault.LastDecayProcessedUtc, later), Is.EqualTo(TimeSpan.FromHours(23)));
            });

            // Restoring the timer gives a whole day, and does not give back what decay took.
            Assert.That(Done(Phylacteries.RestoreTimer(phylactery, hero, user, later)), Is.True);
            vault = Done(Db.CFGetPhylacteryVaults(user.UserId, later)).Single();
            Assert.Multiple(() =>
            {
                Assert.That(vault.Xp, Is.EqualTo(2182));
                Assert.That(CFPhylacteryRules.NextPercent(vault.LastTimerResetUtc, vault.LastDecayProcessedUtc), Is.EqualTo(1), "Back to 1%.");
                Assert.That(CFPhylacteryRules.UntilDecay(vault.LastDecayProcessedUtc, later), Is.EqualTo(TimeSpan.FromHours(24)));
                Assert.That(vault.LastTimerResetUtc, Is.EqualTo(later));
            });

            // A second deposit adds to the vault and leaves its countdown alone.
            SEntMan.System<CFExperienceSystem>().AddXp(hero, 100);
            var evenLater = later + TimeSpan.FromHours(5);
            Assert.That(Done(Phylacteries.Deposit(phylactery, hero, user, evenLater)), Is.True);
            vault = Done(Db.CFGetPhylacteryVaults(user.UserId, evenLater)).Single();
            Assert.Multiple(() =>
            {
                Assert.That(vault.Xp, Is.EqualTo(2272));
                Assert.That(CFPhylacteryRules.UntilDecay(vault.LastDecayProcessedUtc, evenLater), Is.EqualTo(TimeSpan.FromHours(19)));
            });
        });
    }

    [Test]
    public async Task ACharacterWithNothingToGiveIsNotReset()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());

        await Server.WaitAssertion(() =>
        {
            var phylactery = Phylactery();
            var hero = Hero("Fighter");
            Assert.That(Done(Phylacteries.Deposit(phylactery, hero, user, Start)), Is.False);
            Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, Start)), Is.Empty);

            // A monster a ghost took over has a body and no character.
            SEntMan.RemoveComponent<CFPlayerCharacterComponent>(hero);
            SEntMan.System<CFExperienceSystem>().AddXp(hero, 500);
            Assert.That(Done(Phylacteries.Deposit(phylactery, hero, user, Start)), Is.False);
            Assert.That(SEntMan.GetComponent<CFExperienceComponent>(hero).Xp, Is.EqualTo(500));
        });
    }

    /// <summary>A level 3 hero with coins beside a Phylactery, with the ritual begun.</summary>
    private async Task<(Entity<CFPhylacteryComponent> Phylactery, EntityUid Hero)> BeginRitual(NetUserId user)
    {
        Entity<CFPhylacteryComponent> phylactery = default;
        var hero = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            phylactery = Phylactery();
            hero = Hero("Fighter");
            Spawner.GiveWallet(hero, 500);
            SEntMan.System<CFExperienceSystem>().AddXpAndLevelUp(hero, 2500);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Phylacteries.StartRitual(phylactery, hero, user), Is.True);
            Assert.That(Phylacteries.StartRitual(phylactery, hero, user), Is.False, "One ritual at a time.");
        });

        return (phylactery, hero);
    }

    private bool Bleeding(EntityUid phylactery)
    {
        return SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(phylactery, CFPhylacteryVisuals.Active, out var active) && active;
    }

    [Test]
    public async Task TheRitualHoldsTheCharacterDownAndBanksWhenItsTimeIsUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());
        var (phylactery, hero) = await BeginRitual(user);
        var conditions = SEntMan.System<CFConditionSystem>();

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            var ritual = SEntMan.GetComponent<CFPhylacteryRitualComponent>(hero);
            var condition = SEntMan.GetComponent<CFConditionComponent>(hero);
            Assert.Multiple(() =>
            {
                Assert.That(conditions.IsProne(hero), Is.True, "Down, and it cannot stand.");
                Assert.That(condition.Grabber, Is.EqualTo(ritual.Hold), "Held by the phylactery.");
                Assert.That(ritual.Sigil is { } drawn && SEntMan.HasComponent<CFSigilVfxComponent>(drawn), Is.True, "A sigil under it.");
                Assert.That(SEntMan.Count<CFBeamVfxComponent>(), Is.GreaterThan(0), "Lightning from the phylactery.");
                Assert.That(Bleeding(phylactery), Is.True, "Its blood runs.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(3), "Nothing is taken yet.");
                Assert.That(Wallets.Carried(hero), Is.EqualTo(500));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)), Is.Empty);
            });
        });

        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            var vault = Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)).Single();
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFPhylacteryRitualComponent>(hero), Is.False);
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(1));
                Assert.That(Wallets.Carried(hero), Is.EqualTo(0));
                Assert.That(vault.Xp, Is.EqualTo(2250));
                Assert.That(vault.Copper, Is.EqualTo(450));
                Assert.That(SEntMan.GetComponentOrNull<CFConditionComponent>(hero)?.Grabber, Is.Null, "Let go.");
            });
        });
    }

    [Test]
    public async Task CancellingTheRitualLetsGoAndTakesNothing()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());
        var (phylactery, hero) = await BeginRitual(user);

        await RunSeconds(3);

        EntityUid? hold = null;
        EntityUid? sigil = null;
        await Server.WaitAssertion(() =>
        {
            hold = SEntMan.GetComponent<CFPhylacteryRitualComponent>(hero).Hold;
            sigil = SEntMan.GetComponent<CFPhylacteryRitualComponent>(hero).Sigil;
            Phylacteries.CancelRitual(hero);
        });

        await RunSeconds(12);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFPhylacteryRitualComponent>(hero), Is.False);
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(hero).Grabber, Is.Null);
                Assert.That(hold is { } held && SEntMan.EntityExists(held), Is.False, "What held it is gone.");
                Assert.That(sigil, Is.Not.Null);
                Assert.That(Bleeding(phylactery), Is.False, "The blood stops.");
                Assert.That(sigil is { } drawn && SEntMan.EntityExists(drawn), Is.False, "The sigil came apart.");
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(3));
                Assert.That(Wallets.Carried(hero), Is.EqualTo(500));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)), Is.Empty);
            });
        });
    }

    [Test]
    public async Task BeingTakenOutOfReachBreaksTheRitual()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());
        var (phylactery, hero) = await BeginRitual(user);

        await RunSeconds(2);
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(hero, _map.Local(3, 0)));
        await RunSeconds(12);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFPhylacteryRitualComponent>(hero), Is.False);
                Assert.That(SEntMan.GetComponent<CFCombatantComponent>(hero).Level, Is.EqualTo(3));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)), Is.Empty);
            });
        });
    }

    [Test]
    public async Task AWithdrawalIsTheRitualBackwardsAndGivesWhenItsTimeIsUp()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());
        Entity<CFPhylacteryComponent> phylactery = default;
        var heir = EntityUid.Invalid;
        var conditions = SEntMan.System<CFConditionSystem>();

        await Server.WaitAssertion(() =>
        {
            phylactery = Phylactery();
            var fighter = Hero("Fighter", 2);
            Spawner.GiveWallet(fighter, 1000);
            SEntMan.System<CFExperienceSystem>().AddXp(fighter, 400);
            Assert.That(Done(Phylacteries.Deposit(phylactery, fighter, user, DateTime.UtcNow)), Is.True);
            SEntMan.DeleteEntity(fighter);

            heir = Hero("Fighter");
            Spawner.GiveWallet(heir, 0);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Phylacteries.StartRitual(phylactery, heir, user, withdraw: true), Is.True);
            Assert.That(Phylacteries.StartRitual(phylactery, heir, user), Is.False, "One ritual at a time.");
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var ritual = SEntMan.GetComponent<CFPhylacteryRitualComponent>(heir);
            var sigil = ritual.Sigil is { } drawn ? SEntMan.GetComponentOrNull<CFSigilVfxComponent>(drawn) : null;
            Assert.Multiple(() =>
            {
                Assert.That(ritual.Withdraw, Is.True);
                Assert.That(SEntMan.GetComponent<CFConditionComponent>(heir).Grabber, Is.EqualTo(ritual.Hold), "Held, as in a deposit.");
                Assert.That(ritual.Hold, Is.Not.Null);
                Assert.That(conditions.IsProne(heir), Is.True, "And down.");
                Assert.That(sigil, Is.Not.Null, "A sigil under it.");
                Assert.That(sigil?.Appear[0], Is.EqualTo("32"), "Drawn from its last state.");
                Assert.That(sigil?.Vanish[^1], Is.EqualTo("1"), "And undrawn to its first.");
                Assert.That(SEntMan.Count<CFBeamVfxComponent>(), Is.GreaterThan(0), "Lightning to the phylactery.");
                Assert.That(Bleeding(phylactery), Is.True, "Its blood runs.");
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(heir).Xp, Is.EqualTo(0), "Nothing is given yet.");
                Assert.That(Wallets.Carried(heir), Is.EqualTo(0));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)), Has.Count.EqualTo(1));
            });
        });

        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFPhylacteryRitualComponent>(heir), Is.False);
                Assert.That(SEntMan.GetComponent<CFExperienceComponent>(heir).Xp, Is.EqualTo(360));
                Assert.That(Wallets.Carried(heir), Is.EqualTo(900));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)), Is.Empty);
                Assert.That(Bleeding(phylactery), Is.False, "The blood stops.");
            });
        });
    }

    [Test]
    public async Task CancellingAWithdrawalLeavesTheVaultAsItWas()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        var user = new NetUserId(Guid.NewGuid());
        var heir = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            var phylactery = Phylactery();
            var fighter = Hero("Fighter", 2);
            Spawner.GiveWallet(fighter, 1000);
            Assert.That(Done(Phylacteries.Deposit(phylactery, fighter, user, DateTime.UtcNow)), Is.True);
            SEntMan.DeleteEntity(fighter);

            heir = Hero("Fighter");
            Spawner.GiveWallet(heir, 0);
            Assert.That(Phylacteries.StartRitual(phylactery, heir, user, withdraw: true), Is.True);
        });

        await RunSeconds(2);
        await Server.WaitPost(() => Phylacteries.CancelRitual(heir));
        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<CFPhylacteryRitualComponent>(heir), Is.False);
                Assert.That(Wallets.Carried(heir), Is.EqualTo(0));
                Assert.That(Done(Db.CFGetPhylacteryVaults(user.UserId, DateTime.UtcNow)).Single().Copper, Is.EqualTo(900));
            });
        });
    }
}
