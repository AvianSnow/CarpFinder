using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>
/// A party is the only protection between players. Everyone starts Neutral, monsters hunt them, and a Villain stands
/// with the monsters.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPartySystem))]
public sealed class CFPartyTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFPartyTestPlayer
  components:
  - type: MobState
  - type: CFFaction
    faction: Neutral
  - type: CFPlayerCharacter

- type: entity
  id: CFPartyTestVillain
  components:
  - type: MobState
  - type: CFFaction
    faction: Villain
  - type: CFPlayerCharacter

- type: entity
  id: CFPartyTestMonster
  components:
  - type: MobState
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  id: CFPartyTestPet
  components:
  - type: MobState
  - type: CFFaction
    faction: Neutral
  - type: CFCompanion
";

    [Test]
    public async Task OnlyAPartyProtectsPlayersFromEachOther()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var factions = SEntMan.System<CFFactionSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var first = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 0));
            var second = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(1, 0));
            var third = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 1));

            Assert.Multiple(() =>
            {
                Assert.That(factions.CanHarm(first, second), Is.True, "Nobody starts in a party.");
                Assert.That(factions.GetAlliance(first, second), Is.EqualTo(CFAlliance.Neutral));
            });

            party.JoinWith(second, first);
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(first), Is.Not.Empty, "Adding someone makes the party.");
                Assert.That(party.PartyOf(second), Is.EqualTo(party.PartyOf(first)));
                Assert.That(factions.CanHarm(first, second), Is.False);
                Assert.That(factions.CanHarm(second, first), Is.False);
                Assert.That(factions.GetAlliance(first, second), Is.EqualTo(CFAlliance.Party));
                Assert.That(factions.CanHarm(first, third), Is.True, "The third is not in it.");
                Assert.That(party.Members(party.PartyOf(first)), Is.EquivalentTo(new[] { first, second }));
            });

            party.Leave(second);
            Assert.That(factions.CanHarm(first, second), Is.True);
        });
    }

    [Test]
    public async Task MonstersHuntEveryoneButVillains()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var factions = SEntMan.System<CFFactionSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var player = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 0));
            var villain = SEntMan.SpawnAttachedTo("CFPartyTestVillain", map.Local(1, 0));
            var monster = SEntMan.SpawnAttachedTo("CFPartyTestMonster", map.Local(0, 1));
            var tamed = SEntMan.SpawnAttachedTo("CFPartyTestMonster", map.Local(1, 1));

            Assert.Multiple(() =>
            {
                Assert.That(factions.GetAlliance(monster, player), Is.EqualTo(CFAlliance.Opposition));
                Assert.That(factions.GetAlliance(villain, player), Is.EqualTo(CFAlliance.Opposition));
                Assert.That(factions.CanHarm(villain, player), Is.True);
                Assert.That(factions.CanHarm(player, villain), Is.True);
                Assert.That(factions.CanHarm(monster, villain), Is.False, "They are on one side.");
                Assert.That(factions.GetAlliance(monster, villain), Is.EqualTo(CFAlliance.Party));
            });

            // A monster befriended in the world joins the party as a player does.
            party.JoinWith(tamed, player);
            Assert.Multiple(() =>
            {
                Assert.That(factions.CanHarm(tamed, player), Is.False);
                Assert.That(factions.GetAlliance(player, tamed), Is.EqualTo(CFAlliance.Party));
                Assert.That(factions.CanHarm(monster, player), Is.True, "The others still hunt.");
            });
        });
    }

    [Test]
    public async Task ACompanionStandsWithItsOwner()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var factions = SEntMan.System<CFFactionSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var owner = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 0));
            var friend = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(1, 0));
            var pet = SEntMan.SpawnAttachedTo("CFPartyTestPet", map.Local(0, 1));
            var companion = SEntMan.GetComponent<CFCompanionComponent>(pet);
            companion.Summoner = owner;
            SEntMan.Dirty(pet, companion);

            Assert.Multiple(() =>
            {
                Assert.That(factions.CanHarm(owner, pet), Is.False, "Even with no party.");
                Assert.That(factions.CanHarm(friend, pet), Is.True);
            });

            party.JoinWith(friend, owner);
            Assert.That(factions.CanHarm(friend, pet), Is.False, "It is in its owner's party.");
        });
    }

    [Test]
    public async Task APlayerIsFoundByName()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var party = SEntMan.System<CFPartySystem>();
            var player = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 0));
            var monster = SEntMan.SpawnAttachedTo("CFPartyTestMonster", map.Local(1, 0));
            SEntMan.System<MetaDataSystem>().SetEntityName(player, "Valeros Ironhand");
            SEntMan.System<MetaDataSystem>().SetEntityName(monster, "Grub");

            Assert.Multiple(() =>
            {
                Assert.That(party.TryFindByName(" valeros ironhand ", out var found) && found == player);
                Assert.That(party.TryFindByName("Grub", out _), Is.False, "Only player characters are searched.");
            });
        });
    }

    /// <summary>
    /// A harmful spell cannot be aimed at a party member, which is what keeps the outline off them. A helpful one can.
    /// </summary>
    [Test]
    public async Task AHarmfulSpellDoesNotTargetThePartyAndAHelpfulOneDoes()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var effects = SEntMan.System<CFEffectSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var caster = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(0, 0));
            var friend = SEntMan.SpawnAttachedTo("CFPartyTestPlayer", map.Local(1, 0));
            var monster = SEntMan.SpawnAttachedTo("CFPartyTestMonster", map.Local(0, 1));
            party.JoinWith(friend, caster);

            var ignition = SEntMan.Spawn("CFIgnition", MapCoordinates.Nullspace);
            var heal = SEntMan.Spawn("CFHeal", MapCoordinates.Nullspace);
            Assert.Multiple(() =>
            {
                Assert.That(effects.CanTarget(ignition, caster, friend), Is.False);
                Assert.That(effects.CanTarget(ignition, caster, monster), Is.True);
                Assert.That(effects.CanTarget(heal, caster, friend), Is.True);
            });
        });
    }
}
