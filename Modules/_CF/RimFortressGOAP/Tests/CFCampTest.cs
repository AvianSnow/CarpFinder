#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CF.GOAP;
using Content.Server.CF.GOAP.Camp;
using Content.Server.CF.GOAP.Encounters;
using Content.Server.CF.GOAP.Society;
using Content.Server.Gravity;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.CCVar;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cooking;
using Content.Shared.CF.Factions;
using Content.Shared.CF.GOAP;
using Content.Shared.Chat;
using Content.Shared.Gravity;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.GOAP;

[TestFixture]
[TestOf(typeof(CFCampSystem))]
public sealed partial class CFCampTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFCampTestVisitor
  parent: MobHuman
  components:
  - type: CFFaction
    faction: Monster
";

    private sealed partial class ListenerSystem : EntitySystem
    {
        public readonly List<EntityUid> Speakers = new();
        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<EntitySpokeEvent>(args => Speakers.Add(args.Source));
        }
    }

    private CFDevMap _map = default!;
    private EntityUid _visitor;
    private EntityUid _first;
    private EntityUid _second;
    private Entity<CFGOAPTribeComponent> _tribe;
    private CFGOAPSystem Goap => SEntMan.System<CFGOAPSystem>();
    private CFCampComponent Camp(EntityUid uid) => SEntMan.GetComponent<CFCampComponent>(uid);
    private CFGOAPSocialComponent Social(EntityUid uid) => SEntMan.GetComponent<CFGOAPSocialComponent>(uid);
    private CFGOAPComponent Brain(EntityUid uid) => SEntMan.GetComponent<CFGOAPComponent>(uid);

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.NPCEnabled, false));
        await base.DoTeardown();
    }

    // Advance the actual planner explicitly in tests involving reservations, so no unrelated AI moves a target.
    private void Tick(EntityUid uid)
    {
        var brain = Brain(uid);
        brain.NextThink = TimeSpan.Zero;
        Goap.Tick((uid, brain));
    }

    private async Task Setup(int count = 1)
    {
        _map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 8, 2), avoidStructures: true);
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
            _visitor = SEntMan.SpawnAttachedTo("CFCampTestVisitor", _map.Local(6, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _visitor);
            var spawner = SEntMan.SpawnAttachedTo("CFEncounterSpawner", _map.Local(0, 0));
            var group = SEntMan.GetComponent<CFGOAPEncounterSpawnerComponent>(spawner);
            group.Encounter = "KoboldTribe";
            if (count != 6)
            {
                group.Mobs = "CFKoboldWarrior";
                group.Amount = count;
            }
            SEntMan.System<CFGOAPEncounterSystem>().Spawn((spawner, group));
            _tribe = (spawner, SEntMan.GetComponent<CFGOAPTribeComponent>(spawner));
            _tribe.Comp.Appetite = 1;
            _first = group.Members[0];
            _second = group.Members[^1];
            var food = SEntMan.System<SatiationSystem>();
            for (var i = 0; i < count; i++)
            {
                var member = group.Members[i];
                SEntMan.System<SharedTransformSystem>().SetCoordinates(member, _map.Local(i, 0));
                SEntMan.System<CFGOAPDriverSystem>().Wake(member);
                var satiation = SEntMan.GetComponent<SatiationComponent>(member);
                foreach (var type in new[] { SatiationSystem.Hunger, SatiationSystem.Thirst })
                    food.SetValue((member, satiation), type, (float) (food.GetMaximumValue((member, satiation), type) ?? 100));
                Social(member).NextChat = TimeSpan.MaxValue;
                Goap.Think((member, Brain(member)));
            }

            Assert.That(SEntMan.HasComponent<CFCampComponent>(_first), Is.True);
        });
    }

    private void StartNap()
    {
        Camp(_first).Rest = 10;
        Tick(_first);
        var brain = Brain(_first);
        Assert.That(brain.Goal?.Id, Is.EqualTo("CFCampRest"), ((CFGOAPFact) brain.Facts).ToString());
        Assert.That(SEntMan.HasComponent<SleepingComponent>(_first), Is.True);
    }

    [Test]
    public async Task TiredKoboldRestsThenWakesWithoutAPlayerBedTimer()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            StartNap();
            Assert.That(Camp(_first).WakeAt, Is.InRange(70f, 90f));
            Server.CfgMan.SetCVar(CCVars.NPCEnabled, true);
        });
        await Pair.RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 17);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Camp(_first).Rest, Is.GreaterThanOrEqualTo(68f));
            Assert.That(SEntMan.HasComponent<SleepingComponent>(_first), Is.False);
            Assert.That(Brain(_first).Awake, Is.True);
        });
    }

    [Test]
    public async Task DamageWakesTheSleeperAndFreesTheBed()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            var bed = SEntMan.SpawnAttachedTo("CFWoodenBed", _map.Local(1, 0));
            StartNap();
            Assert.That(Camp(_first).Bed, Is.EqualTo(bed));
            Assert.That(_tribe.Comp.Claims.ContainsKey(bed), Is.True);
            var hit = new CFDamagedEvent(_visitor, 2);
            SEntMan.EventBus.RaiseLocalEvent(_first, ref hit);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(_first), Is.False);
            Assert.That(_tribe.Comp.Claims.ContainsKey(bed), Is.False);
            Tick(_first);
            Assert.That(Camp(_first).Offer, Is.Null);
        });
    }

    [Test]
    public async Task MagicCanKeepAKoboldAsleepAfterItsNapEnds()
    {
        await Setup();
        var stillAsleep = false;
        await Server.WaitPost(() =>
        {
            StartNap();
            SEntMan.System<StatusEffectsSystem>().TryAddStatusEffectDuration(_first, SleepingSystem.StatusEffectForcedSleeping, null);
            Goap.Shutdown((_first, Brain(_first)));
            stillAsleep = Camp(_first).Nap == null && SEntMan.HasComponent<SleepingComponent>(_first);
        });
        Assert.That(stillAsleep, Is.True);
    }

    [Test]
    public async Task TheCampNeverTakesOverUnrelatedMonsters()
    {
        await Setup();
        var optedIn = new List<string>();
        await Server.WaitPost(() =>
        {
            foreach (var id in new[] { "CFMobGoblinWarriorMelee", "CFKoboldWarrior" })
            {
                var monster = SEntMan.SpawnAttachedTo(id, _map.Local(4, 0));
                Goap.Think((monster, Brain(monster)));
                if (SEntMan.HasComponent<CFCampComponent>(monster)
                    || Brain(monster).Goals.Any(goal => goal.Id.StartsWith("CFCamp", StringComparison.Ordinal)))
                    optedIn.Add(id);
            }
        });
        Assert.That(optedIn, Is.Empty);
    }

    [Test]
    public async Task ProximityEndsOnlyTheSleepThisModuleStarted()
    {
        await Setup();
        await Server.WaitAssertion(() =>
        {
            StartNap();
            Brain(_first).WakeFeet = 5;
            Tick(_first);
            Assert.That(Camp(_first).Offer, Is.Null);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(_first), Is.False);
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(_first), Is.True);
            Brain(_first).WakeFeet = 60;
            Camp(_first).RestAfter = TimeSpan.Zero;
            Tick(_first);
            Assert.That(Camp(_first).Offer, Is.Null);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(_first), Is.True);
        });
    }

    private void Invite()
    {
        Social(_first).NextChat = TimeSpan.Zero;
        Tick(_first);
        Assert.That(Camp(_first).Partner, Is.EqualTo(_second), $"Goal {Brain(_first).Goal}, facts {(CFGOAPFact) Brain(_first).Facts}");
        Tick(_second);
        Assert.That(Camp(_second).Accepted, Is.True,
            $"Offer {Camp(_second).Offer}, goal {Brain(_second).Goal}, facts {(CFGOAPFact) Brain(_second).Facts}");
    }

    [Test]
    public async Task ConversationHasTwoSpeakersAndReleasesBothClaims()
    {
        await Setup(2);
        await Server.WaitAssertion(() =>
        {
            Invite();
            SEntMan.System<ListenerSystem>().Speakers.Clear();
            Tick(_first);
        });
        for (var i = 0; i < 2; i++)
        {
            await Pair.RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 2);
            await Server.WaitPost(() => Tick(_first));
        }
        await Server.WaitAssertion(() =>
        {
            var lines = SEntMan.System<ListenerSystem>().Speakers.Where(uid => uid == _first || uid == _second);
            Assert.That(lines, Is.EqualTo(new[] { _first, _second, _first }));
            Assert.That(Camp(_first).Partner, Is.Null);
            Assert.That(Camp(_second).Partner, Is.Null);
            Assert.That(_tribe.Comp.Claims, Is.Empty);
            Assert.That(Social(_first).NextChat, Is.GreaterThan(Server.ResolveDependency<IGameTiming>().CurTime));
        });
    }

    [Test]
    public async Task APlayerTakingControlCancelsTheInvitation()
    {
        await Setup(2);
        await Server.WaitAssertion(() =>
        {
            Invite();
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _second);
            Assert.That(Brain(_second).Awake, Is.False);
            Assert.That(Camp(_first).Partner, Is.Null);
            Assert.That(_tribe.Comp.Claims, Is.Empty);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(_second), Is.False);
        });
    }

    [Test]
    public async Task FriendlyCampSpawnsEquippedAndStaysAtPeaceWithAVisitor()
    {
        var map = await Pair.CreateTestMap();
        EntityUid marker = default;
        await Server.WaitPost(() =>
        {
            // The usual test arena only has narrow strips of clear floor.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            SEntMan.System<GravitySystem>().EnableGravity(map.Grid.Owner, gravity);
            var maps = SEntMan.System<SharedMapSystem>();
            for (var x = -6; x <= 6; x++)
            for (var y = -6; y <= 6; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            _visitor = SEntMan.SpawnAttachedTo("CFCampTestVisitor", new EntityCoordinates(map.Grid.Owner, 0.5f, -2.5f));
            SEntMan.System<CFFactionSystem>().SetFaction(_visitor, "Neutral");
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _visitor);
            marker = SEntMan.SpawnAttachedTo("CFEncounterSpawnerCommonerCamp", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            Server.CfgMan.SetCVar(CCVars.NPCEnabled, true);
        });

        var timing = Server.ResolveDependency<IGameTiming>();
        var rested = false;
        var talked = false;
        var cooked = false;
        var served = false;
        var hostile = false;
        var members = new List<EntityUid>();
        var equipped = false;
        var friendly = false;
        var awake = false;
        var state = "";
        for (var second = 1; second <= 90; second++)
        {
            await Pair.RunTicksSync(timing.TickRate);
            await Server.WaitPost(() =>
            {
                var tribes = SEntMan.System<CFGOAPTribeSystem>();
                var tribe = SEntMan.GetComponent<CFGOAPTribeComponent>(marker);
                members = tribes.Members(marker);
                if (second == 2)
                    tribes.Hear((marker, tribe), _visitor, "Hello!", SEntMan.System<SharedTransformSystem>().GetMapCoordinates(_visitor), 10f);
                if (second is 1 or 5 or 20 or 40 or 60 or 90)
                    state += $" {second}s ({members.Count} alive) " + string.Join(", ", members.Select(uid =>
                        $"{Social(uid).Job}/{Brain(uid).Goal?.Id}/{Social(uid).Chore}/{SEntMan.GetComponent<CFCombatantComponent>(uid).CurrentHp}hp"));
                equipped |= tribe is { Fires.Count: > 0, Cookers.Count: > 0, Chest: not null };
                cooked |= tribe.Cookers.Any(pan => SEntMan.TryGetComponent(pan, out CFFoodHolderComponent? holder) && holder.FoodData != null);
                served |= tribe.Stock.Values.Any(store => store.Prepared > 0);
                friendly = members.All(uid => tribes.AtPeaceWith(uid, _visitor)
                    && !SEntMan.System<CFFactionSystem>().CanHarm(uid, _visitor)
                    && !SEntMan.System<CFFactionSystem>().CanHarm(_visitor, uid));
                hostile |= members.Any(uid => Brain(uid).Target == _visitor || Brain(uid).Goal?.Id == "Parley");
                foreach (var member in members)
                {
                    if (!SEntMan.TryGetComponent(member, out CFCampComponent? camp))
                        continue;

                    rested |= camp.Nap != null;
                    talked |= camp.Turn > 0;
                }

                awake = members.All(uid => !SEntMan.HasComponent<SleepingComponent>(uid));
            });
            if (second >= 40 && served && rested && awake && talked)
                break;
        }

        TestContext.Out.WriteLine(state);
        Assert.That(members, Has.Count.EqualTo(4), state);
        Assert.That(friendly && !hostile, Is.True, "Visitors should never be targeted or asked for tribute.");
        Assert.That(equipped, Is.True, "The cook needs a fire, a pan and a pantry.");
        Assert.That(rested && awake, Is.True, "A traveler should demonstrate a nap and wake up.");
        Assert.That(cooked || served, Is.True, "The cook should finish a dish from the stocked crate.");
        Assert.That(served, Is.True, "A plated meal should reach the pantry.");
        Assert.That(talked, Is.True, "At least one conversation should start during the visit.");
    }

    [Test]
    public async Task ARealKitchenJobUsesTheTribesCookAndUtensils()
    {
        // A solo leader also farms and reports missing seedbeds first. Use the normal six jobs here.
        await Setup(6);
        string? goal = null;
        var chore = CFChoreKind.None;
        var claimed = false;
        var released = false;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnAttachedTo("Bonfire", _map.Local(4, 1));
            var crate = SEntMan.SpawnAttachedTo("CFSmallWoodenCrate", _map.Local(5, 1));
            var cabbage = SEntMan.SpawnAttachedTo("CFFoodCabbage", _map.Local(5, 1));
            SEntMan.System<SharedStorageSystem>().Insert(crate, cabbage, out _);
            var tribes = SEntMan.System<CFGOAPTribeSystem>();
            tribes.Survey(_tribe);
            var cook = tribes.Members(_tribe).Single(uid => Social(uid).Job == CFTribeJob.Cook);
            Tick(cook);
            goal = Brain(cook).Goal?.Id;
            chore = Social(cook).Chore;
            claimed = Social(cook).Errand is { } pan && _tribe.Comp.Cookers.Contains(pan)
                && _tribe.Comp.Claims.TryGetValue(pan, out var claim) && claim.Worker == cook;
            Goap.Shutdown((cook, Brain(cook)));
            released = _tribe.Comp.Claims.Count == 0;
        });
        Assert.That(goal, Is.EqualTo("CFCampCook"));
        Assert.That(chore, Is.EqualTo(CFChoreKind.LoadCooker));
        Assert.That(claimed, Is.True);
        Assert.That(released, Is.True);
    }
}
