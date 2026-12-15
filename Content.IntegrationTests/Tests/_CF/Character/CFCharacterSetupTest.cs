using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Client.CF.Character;
using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Items;
using Content.Shared.CF.Preferences;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CF.Shop;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Client.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>What a character needs before it can join, buying several of an item, and what it wears.</summary>
[TestFixture]
[TestOf(typeof(CFCharacterRequirements))]
public sealed class CFCharacterSetupTest : GameTest
{
    private const string Job = "CFAdventurer";
    private const string Potion = "CFLoadoutHealingPotion";
    private const string PotionItem = "CFHealingPotionMinor";

    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true };

    private IPrototypeManager Prototypes => Server.ProtoMan;

    private HumanoidCharacterProfile Complete()
    {
        var build = new CFCharacterBuildData
        {
            Background = Prototypes.EnumeratePrototypes<CFBackgroundPrototype>().First().ID,
            Class = Prototypes.EnumeratePrototypes<CFClassPrototype>().First().ID,
        };
        return new HumanoidCharacterProfile().WithCFBuild(build).WithJobPriority(Job, JobPriority.High);
    }

    private HumanoidCharacterProfile WithPotions(int copies)
    {
        var profile = Complete();
        var role = new RoleLoadout(CFLoadouts.Role);
        role.SelectedLoadouts["CFGearBasics"] = new List<Loadout> { new() { Prototype = Potion } };
        var build = profile.CFBuild.Clone();
        CFCoins.SetCopies(build, Potion, copies);
        return profile.WithLoadout(role).WithCFBuild(build);
    }

    private int PotionPrice => CFCoins.EntityPrice(Prototypes.Index<EntityPrototype>(PotionItem));

    [Test]
    public async Task ANewCharacterStillNeedsABackgroundClassAndJob()
    {
        List<LocId> missing = default!;
        await Server.WaitPost(() => missing = CFCharacterRequirements.Missing(Prototypes, new HumanoidCharacterProfile()));

        Assert.That(missing.Select(id => id.Id), Is.EqualTo(new[]
        {
            "cf-character-missing-background",
            "cf-character-missing-class",
            "cf-character-missing-job",
        }));
    }

    [Test]
    public async Task ACharacterWithAllFourIsComplete()
    {
        var count = -1;
        await Server.WaitPost(() => count = CFCharacterRequirements.Missing(Prototypes, Complete()).Count);

        Assert.That(count, Is.EqualTo(0));
    }

    [Test]
    public async Task AJobSetToNeverIsNotAChoice()
    {
        List<LocId> missing = default!;
        await Server.WaitPost(() => missing = CFCharacterRequirements.Missing(Prototypes, Complete().WithJobPriority(Job, JobPriority.Never)));

        Assert.That(missing.Select(id => id.Id), Is.EqualTo(new[] { "cf-character-missing-job" }));
    }

    [Test]
    public async Task OnlyAFinishedCharacterCanReadyUp()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        var session = Pair.Player!;
        var before = PlayerGameStatus.ReadyToPlay;
        var after = PlayerGameStatus.NotReadyToPlay;

        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CFCVars.RequireCompleteCharacter, true);

            // A new account starts with a finished premade hero, so the unfinished character is made here.
            prefs.SetProfile(session.UserId, 0, new HumanoidCharacterProfile()).Wait();
            ticker.ToggleReady(session, true);
            before = ticker.PlayerGameStatuses[session.UserId];
            prefs.SetProfile(session.UserId, 0, Complete()).Wait();
            ticker.ToggleReady(session, true);
            after = ticker.PlayerGameStatuses[session.UserId];
            ticker.ToggleReady(session, false);
            Server.CfgMan.SetCVar(CFCVars.RequireCompleteCharacter, false);
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            Assert.That(after, Is.EqualTo(PlayerGameStatus.ReadyToPlay));
        });
    }

    [Test]
    public async Task ExtraCopiesAreChargedAndGiven()
    {
        List<(string Item, int Count)> copies = default!;
        int left = 0, remaining = 0, expected = 0;
        await Server.WaitPost(() =>
        {
            var profile = WithPotions(2);
            copies = CFCoins.AffordableCopies(profile, Prototypes, out left);
            remaining = CFCoins.Remaining(profile, Prototypes);
            expected = CFCoins.StartingCopper(1) - PotionPrice * 3;
        });

        Assert.Multiple(() =>
        {
            Assert.That(copies, Is.EqualTo(new[] { (PotionItem, 2) }));
            Assert.That(left, Is.EqualTo(expected));
            Assert.That(remaining, Is.EqualTo(expected), "The shop's purse and the one at spawn agree.");
        });
    }

    [Test]
    public async Task EveryJobSharesWhatWasBought()
    {
        var roles = new List<string>();
        await Server.WaitPost(() =>
        {
            foreach (var group in Prototypes.EnumeratePrototypes<CFJobGroupPrototype>())
            {
                foreach (var job in group.Roles)
                {
                    roles.Add(CFLoadouts.RoleFor(job, Prototypes));
                }
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(roles, Is.Not.Empty);
            Assert.That(roles, Is.All.EqualTo(CFLoadouts.Role));
            Assert.That(Prototypes.HasIndex<RoleLoadoutPrototype>(CFLoadouts.Role));
        });
    }

    /// <summary>A character saved with the Alpha job and its own loadout keeps the job, the gear and the spare copies.</summary>
    [Test]
    public async Task AnOldCharacterKeepsItsJobAndGear()
    {
        var jobs = new Dictionary<ProtoId<JobPrototype>, JobPriority> { ["CFBeta"] = JobPriority.High, ["CFAlpha"] = JobPriority.Low };
        var loadouts = new Dictionary<string, RoleLoadout>();
        var build = new CFCharacterBuildData();
        await Server.WaitPost(() =>
        {
            var beta = new RoleLoadout("JobCFBeta");
            beta.SelectedLoadouts["CFGearBasics"] = new List<Loadout> { new() { Prototype = Potion } };
            loadouts["JobCFBeta"] = beta;
            loadouts["JobCFAlpha"] = new RoleLoadout("JobCFAlpha");
            build.LoadoutCopies["JobCFBeta/" + Potion] = 2;
            build.LoadoutCopies["JobCFAlpha/" + Potion] = 7;

            CFLoadouts.Migrate(jobs, loadouts, build);
        });

        Assert.Multiple(() =>
        {
            Assert.That(jobs.Keys.Select(job => job.Id), Is.EquivalentTo(new[] { Job }));
            Assert.That(jobs[Job], Is.EqualTo(JobPriority.High));
            Assert.That(loadouts.Keys, Is.EquivalentTo(new[] { CFLoadouts.Role }));
            Assert.That(loadouts[CFLoadouts.Role].Role.Id, Is.EqualTo(CFLoadouts.Role));
            Assert.That(loadouts[CFLoadouts.Role].SelectedLoadouts["CFGearBasics"].Single().Prototype.Id, Is.EqualTo(Potion));
            Assert.That(build.LoadoutCopies, Is.EquivalentTo(new Dictionary<string, int> { [Potion] = 2 }));
        });
    }

    /// <summary>
    /// Bought gear that finds no free hand is hung on the body or packed, and only then left on the ground.
    /// </summary>
    [Test]
    public async Task BoughtGearIsWornOrPackedBeforeItIsDropped()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<StationSpawningSystem>().EquipStartingGear(mob, new ProtoId<StartingGearPrototype>("CFCommonClothes"));
            var shop = SEntMan.System<Content.Server.CF.Shop.CFShopSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            var containers = SEntMan.System<Robust.Shared.Containers.SharedContainerSystem>();

            var swords = new List<EntityUid>();
            for (var i = 0; i < 3; i++)
            {
                var sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(0, 0));
                shop.Give(mob, sword, wear: true);
                swords.Add(sword);
            }

            var potion = SEntMan.SpawnAttachedTo(PotionItem, map.Local(0, 0));
            shop.Give(mob, potion, wear: true);

            inventory.TryGetSlotEntity(mob, "belt", out var belt);
            inventory.TryGetSlotEntity(mob, "back", out var bag);
            Assert.Multiple(() =>
            {
                Assert.That(hands.IsHolding(mob, swords[0]), "The first two go in the hands.");
                Assert.That(hands.IsHolding(mob, swords[1]));
                Assert.That(belt, Is.EqualTo(swords[2]), "The third hangs from the belt.");
                Assert.That(containers.TryGetContainingContainer(potion, out var holder) ? holder.Owner : EntityUid.Invalid,
                    Is.Not.EqualTo(EntityUid.Invalid), "The potion is on the body or in the bag, not on the ground.");
            });
        });
    }

    [Test]
    public async Task BuyingInTheLobbyLeavesSomethingToSave()
    {
        HumanoidCharacterProfile saved = default!;
        await Server.WaitPost(() => saved = Complete().WithLoadout(new RoleLoadout(CFLoadouts.Role)));
        await Client.WaitAssertion(() =>
        {
            var session = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalSession;
            var editing = saved.Clone();
            Assert.That(CFBuilderRole.TryGet(editing, session, Client.ProtoMan, out _, out var role));
            Assert.That(role.AddLoadout("CFWeaponsMelee", "CFLoadoutBattleAxe", Client.ProtoMan));

            var bought = editing.WithLoadout(role);
            Assert.That(bought.MemberwiseEquals(saved), Is.False, "The editor sees a change, so Save lights up.");
            Assert.That(saved.Loadouts[CFLoadouts.Role].SelectedLoadouts.Values.SelectMany(picks => picks)
                .Any(pick => pick.Prototype == "CFLoadoutBattleAxe"), Is.False, "The saved profile is untouched.");
        });
    }

    [Test]
    public async Task ACheatedCartIsCutToWhatThePurseHolds()
    {
        List<(string Item, int Count)> copies = default!;
        int left = -1, expected = 0;
        await Server.WaitPost(() =>
        {
            copies = CFCoins.AffordableCopies(WithPotions(int.MaxValue), Prototypes, out left);
            expected = Math.Min(CFCoins.MaxCopies, (CFCoins.StartingCopper(1) - PotionPrice) / PotionPrice);
        });

        Assert.Multiple(() =>
        {
            Assert.That(copies.Single().Count, Is.EqualTo(expected));
            Assert.That(left, Is.GreaterThanOrEqualTo(0));
        });
    }

    [Test]
    public async Task TheSetupShopListsWhatTheJobCanBuy()
    {
        HumanoidCharacterProfile profile = default!;
        await Server.WaitPost(() => profile = Complete());
        var listed = 0;
        await Client.WaitPost(() =>
        {
            var tab = new BuilderShopTab();
            tab.Rebuild(
                profile,
                Client.ResolveDependency<IPlayerManager>().LocalSession,
                IoCManager.Instance,
                Client.ProtoMan,
                () => profile,
                _ => { });
            listed = tab.Children.OfType<CFShopView>().Single().ListingCount;
        });

        Assert.That(listed, Is.GreaterThan(0));
    }

    [Test]
    public async Task ExtraCopiesSurviveBeingSaved()
    {
        CFCharacterBuildData build = default!, loaded = default!;
        await Server.WaitPost(() =>
        {
            var serialization = Server.ResolveDependency<ISerializationManager>();
            build = new CFCharacterBuildData();
            CFCoins.SetCopies(build, Potion, 4);
            build.BonusSkillFeats[3] = "CFAssurance";
            build.BonusSkillIncreases[2] = "Athletics";

            // The database stores the build as JSON, which is the step that has lost data before.
            var json = serialization.WriteValue(build, notNullableOverride: true).ToJsonNode();
            loaded = serialization.Read<CFCharacterBuildData>(json.ToDataNode(), notNullableOverride: true);
        });

        Assert.That(loaded, Is.EqualTo(build));
    }

    [Test]
    public async Task EveryJobDressesItsCharacter()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        var worn = new List<string>();
        var undressed = new List<string>();
        await Server.WaitPost(() =>
        {
            foreach (var group in Prototypes.EnumeratePrototypes<CFJobGroupPrototype>())
            {
                foreach (var job in group.Roles)
                {
                    if (Prototypes.Index(job).StartingGear == null)
                        undressed.Add(job);
                }
            }

            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<StationSpawningSystem>().EquipStartingGear(mob, new ProtoId<StartingGearPrototype>("CFCommonClothes"));
            var inventory = SEntMan.System<InventorySystem>();
            foreach (var slot in new[] { "jumpsuit", "shoes", "back" })
            {
                inventory.TryGetSlotEntity(mob, slot, out var item);
                worn.Add(item == null ? null : SEntMan.GetComponent<MetaDataComponent>(item.Value).EntityPrototype?.ID);
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(undressed, Is.Empty);
            Assert.That(worn, Is.EqualTo(new[] { "CFClothingCommonOutfit", "CFClothingCommonShoes", "CFAdventurersKit" }));
        });
    }

    [Test]
    public async Task EveryoneStartsWithTheirCoinInAWalletInAPocket()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<StationSpawningSystem>().EquipStartingGear(mob, new ProtoId<StartingGearPrototype>("CFCommonClothes"));

            var wallet = SEntMan.System<Content.Server.CF.Character.CFCharacterSpawnSystem>().GiveWallet(mob, 1234);

            SEntMan.System<InventorySystem>().TryGetSlotEntity(mob, "pocket1", out var pocket);
            Assert.Multiple(() =>
            {
                Assert.That(pocket, Is.EqualTo(wallet));
                Assert.That(SEntMan.System<CFWalletSystem>().Total(mob), Is.EqualTo(1234));
            });
        });
    }

    [Test]
    public async Task TheAdventurersKitIsPackedAndCanBeCarried()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        var packed = new List<string>();
        int tenths = 0, water = 0, nutriment = 0;
        await Server.WaitPost(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            SEntMan.System<StationSpawningSystem>().EquipStartingGear(mob, new ProtoId<StartingGearPrototype>("CFCommonClothes"));
            SEntMan.System<InventorySystem>().TryGetSlotEntity(mob, "back", out var kit);

            var containers = SEntMan.System<SharedContainerSystem>();
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            foreach (var item in containers.GetContainer(kit!.Value, "storagebase").ContainedEntities)
            {
                packed.Add(SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID);
                foreach (var (_, solution) in solutions.EnumerateSolutions(item))
                {
                    water += solution.Comp.Solution.GetTotalPrototypeQuantity("Water").Int();
                    nutriment += solution.Comp.Solution.GetTotalPrototypeQuantity("Nutriment").Int();
                }
            }

            tenths = SEntMan.System<CFEncumbranceSystem>().CarriedTenths(mob);
        });

        Assert.Multiple(() =>
        {
            Assert.That(packed, Is.EquivalentTo(new[] { "CFRope", "CFTorch", "CFLighter", "CFRation", "CFCanteenWater", "CFSurvivalKnife" }));
            Assert.That(water, Is.EqualTo(60));
            Assert.That(nutriment, Is.EqualTo(20));
            Assert.That(tenths, Is.LessThanOrEqualTo(20), "A new character has room left for armor.");
        });
    }
}
