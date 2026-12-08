using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Party;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Party;

/// <summary>
/// The party menu's rules on the server: an invite adds nobody until it is accepted, whoever starts a party leads it
/// and alone invites to it and removes from it, a new party takes nobody along, and the party a job gives its
/// characters, Adventurers, is nobody's to change.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPartyMenuServerSystem))]
public sealed class CFPartyMenuTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFPartyMenuTestPlayer
  components:
  - type: MobState
  - type: CFFaction
    faction: Neutral
  - type: CFPlayerCharacter

- type: entity
  id: CFPartyMenuTestMonster
  components:
  - type: MobState
  - type: CFFaction
    faction: Monster
";

    [Test]
    public async Task AnInviteAddsNobodyUntilItIsAccepted()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var factions = SEntMan.System<CFFactionSystem>();
            var meta = SEntMan.System<MetaDataSystem>();
            var asha = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 0));
            var borin = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 0));
            var bora = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 1));
            var monster = SEntMan.SpawnAttachedTo("CFPartyMenuTestMonster", map.Local(1, 1));
            meta.SetEntityName(asha, "Asha Menutest");
            meta.SetEntityName(borin, "Borin Menutest");
            meta.SetEntityName(bora, "Bora Menutest");
            meta.SetEntityName(monster, "Grub Menutest");

            Assert.Multiple(() =>
            {
                Assert.That(menu.Invite(asha, "Nobody Menutest", out _), Is.False, "Nobody has that name.");
                Assert.That(menu.Invite(asha, "Bor", out _), Is.False, "Two characters match, so neither is asked.");
                Assert.That(menu.Invite(asha, "asha menutest", out _), Is.False, "Not yourself.");
                Assert.That(menu.Invite(asha, "Grub", out _), Is.False, "A monster is not a player character.");
                Assert.That(menu.Invite(monster, "Asha Menutest", out _), Is.False, "And a monster invites nobody.");
            });

            Assert.That(menu.Invite(asha, "borin", out _), Is.True, "A part of one name is enough.");
            Assert.Multiple(() =>
            {
                Assert.That(menu.Invite(asha, "Borin Menutest", out _), Is.False, "One invite at a time.");
                Assert.That(party.PartyOf(borin), Is.Empty, "Asked, not added.");
                Assert.That(factions.CanHarm(asha, borin), Is.True);
                Assert.That(menu.BuildState(borin).Invites, Has.Count.EqualTo(1));
                Assert.That(menu.BuildState(borin).Invites[0].Name, Is.EqualTo("Asha Menutest"));
                Assert.That(menu.BuildState(asha).Members, Has.Count.EqualTo(1), "Alone, the list is yourself.");
            });

            Assert.That(menu.Answer(borin, asha, true, out _), Is.True);
            var name = party.PartyOf(asha);
            Assert.Multiple(() =>
            {
                Assert.That(name, Is.Not.Empty, "Accepting makes the party.");
                Assert.That(party.PartyOf(borin), Is.EqualTo(name));
                Assert.That(factions.CanHarm(asha, borin), Is.False);
                Assert.That(menu.BuildState(borin).Invites, Is.Empty);
                Assert.That(menu.Answer(borin, asha, true, out _), Is.False, "An invite is answered once.");
                Assert.That(menu.Invite(asha, "Borin Menutest", out _), Is.False, "Already in the party.");
                Assert.That(party.LeaderOf(name), Is.EqualTo(asha), "Whoever asked leads the party that made.");
                Assert.That(menu.Invite(borin, "Bora Menutest", out _), Is.False, "Only the leader invites.");
            });

            var state = menu.BuildState(borin);
            Assert.Multiple(() =>
            {
                Assert.That(state.CanUse, Is.True);
                Assert.That(state.Party, Is.EqualTo(name));
                Assert.That(state.Members, Has.Count.EqualTo(2));
                Assert.That(state.Members[0].Name, Is.EqualTo("Asha Menutest"), "Sorted by name.");
                Assert.That(state.Members[0].IsSelf, Is.False);
                Assert.That(state.Members[0].IsLeader, Is.True);
                Assert.That(state.Members[1].IsLeader, Is.False);
                Assert.That(state.CanInvite, Is.False);
                Assert.That(state.CanRemove, Is.False);
                Assert.That(menu.BuildState(asha).CanInvite, Is.True);
                Assert.That(menu.BuildState(asha).CanRemove, Is.True);
                Assert.That(state.Members[1].IsSelf, Is.True);
                Assert.That(state.Members[0].Status, Is.EqualTo(CFPartyStatus.Alive));
            });

            // Declining leaves things as they were.
            Assert.That(menu.Invite(asha, "Bora Menutest", out _), Is.True);
            Assert.That(menu.Answer(bora, asha, false, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(bora), Is.Empty);
                Assert.That(menu.BuildState(bora).Invites, Is.Empty);
                Assert.That(menu.BuildState(monster).CanUse, Is.False);
            });
        });
    }

    [Test]
    public async Task ANewPartyTakesNobodyAlongAndItsMakerLeadsIt()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var meta = SEntMan.System<MetaDataSystem>();
            var first = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 0));
            var second = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 0));
            var third = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 1));
            var outsider = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 1));
            meta.SetEntityName(first, "Anka Newtest");
            meta.SetEntityName(second, "Brom Newtest");
            meta.SetEntityName(third, "Cira Newtest");
            meta.SetEntityName(outsider, "Dov Newtest");

            // As the Adventurer job does for each of its characters.
            party.Join(first, "Adventurers");
            party.Join(second, "Adventurers");
            party.Join(third, "Adventurers");
            party.Join(outsider, "Menutest Crows");

            Assert.Multiple(() =>
            {
                Assert.That(menu.JobParty("adventurers"), Is.EqualTo("Adventurers"), "The Adventurer job gives it.");
                Assert.That(menu.JobParty("Menutest Crows"), Is.Null);
                Assert.That(menu.Leader("Adventurers"), Is.Null, "A job's party has no leader.");
                Assert.That(menu.Remove(first, second, out _), Is.False, "So nobody is removed from it.");
                Assert.That(party.PartyOf(second), Is.EqualTo("Adventurers"));
                Assert.That(menu.BuildState(first).CanRemove, Is.False);
                Assert.That(menu.BuildState(first).CanInvite, Is.True, "Anyone in it can ask someone back in.");
            });

            Assert.Multiple(() =>
            {
                Assert.That(menu.NewParty(first, "   ", out _), Is.False, "A name has to be something.");
                Assert.That(menu.NewParty(first, new string('x', CFPartyRules.MaxNameLength + 1), out _), Is.False);
                Assert.That(menu.NewParty(first, "menutest crows", out _), Is.False,
                    "Taking another party's name would be joining it uninvited.");
                Assert.That(menu.NewParty(outsider, "ADVENTURERS", out _), Is.False, "The job's party included.");
                Assert.That(party.PartyOf(first), Is.EqualTo("Adventurers"));
                Assert.That(party.PartyOf(outsider), Is.EqualTo("Menutest Crows"));
            });

            Assert.That(menu.NewParty(first, "  Menutest Dragons ", out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(first), Is.EqualTo("Menutest Dragons"));
                Assert.That(party.PartyOf(second), Is.EqualTo("Adventurers"), "Nobody is pulled along.");
                Assert.That(party.PartyOf(third), Is.EqualTo("Adventurers"));
                Assert.That(party.Members("Menutest Dragons"), Is.EquivalentTo(new[] { first }));
                Assert.That(party.LeaderOf("Menutest Dragons"), Is.EqualTo(first), "Whoever makes it leads it.");
            });

            // The leader brings two in, and only the leader takes one out.
            Assert.That(menu.Invite(first, "Brom Newtest", out _), Is.True);
            Assert.That(menu.Answer(second, first, true, out _), Is.True);
            Assert.That(menu.Invite(first, "Cira Newtest", out _), Is.True);
            Assert.That(menu.Answer(third, first, true, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(party.Members("Menutest Dragons"), Is.EquivalentTo(new[] { first, second, third }));
                Assert.That(party.Members("Adventurers"), Is.Empty);
                Assert.That(menu.Remove(second, third, out _), Is.False, "A member removes nobody.");
                Assert.That(menu.Remove(outsider, second, out _), Is.False, "Nor does someone outside.");
                Assert.That(menu.Invite(second, "Dov Newtest", out _), Is.False, "And a member invites nobody.");
                Assert.That(party.PartyOf(third), Is.EqualTo("Menutest Dragons"));
            });

            Assert.That(menu.Remove(first, third, out _), Is.True);
            Assert.That(party.PartyOf(third), Is.Empty);

            // A leader who leaves is followed by the next member.
            Assert.That(menu.Remove(first, first, out _), Is.True, "Removing yourself is leaving.");
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(first), Is.Empty);
                Assert.That(party.LeaderOf("Menutest Dragons"), Is.EqualTo(second));
                Assert.That(menu.Remove(first, second, out _), Is.False, "Out of the party, out of its menu.");
            });

            // The way back into the job's party is an invite from someone in it.
            party.Join(third, "Adventurers");
            Assert.That(menu.Invite(third, "Anka Newtest", out _), Is.True);
            Assert.That(menu.Answer(first, third, true, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(first), Is.EqualTo("Adventurers"));
                Assert.That(party.LeaderOf("Adventurers"), Is.Null);
            });
        });
    }
}
