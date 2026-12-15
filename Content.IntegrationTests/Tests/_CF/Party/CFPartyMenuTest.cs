using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Party;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Robust.Server.GameObjects;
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
    public async Task TheMenuIsSentOnlyWhenItChanges()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var ui = SEntMan.System<UserInterfaceSystem>();
            var asha = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 0));
            var borin = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 0));

            Assert.That(ui.HasUi(asha, CFPartyMenuUiKey.Key), "Every player character carries the party menu.");

            ui.OpenUi(asha, CFPartyMenuUiKey.Key, asha);
            Assert.That(ui.IsUiOpen(asha, CFPartyMenuUiKey.Key, asha));
            Assert.That(ui.TryGetUiState<CFPartyMenuState>(asha, CFPartyMenuUiKey.Key, out var first), "Opening sends it.");

            menu.Refresh(asha);
            ui.TryGetUiState<CFPartyMenuState>(asha, CFPartyMenuUiKey.Key, out var same);
            Assert.That(same, Is.SameAs(first), "Nothing changed, so nothing is sent.");

            party.Join(borin, "Menutest Band");
            party.Join(asha, "Menutest Band");
            menu.Refresh(asha);
            ui.TryGetUiState<CFPartyMenuState>(asha, CFPartyMenuUiKey.Key, out var changed);
            Assert.That(changed, Is.Not.SameAs(first), "Joining a party changes the menu.");
            Assert.That(changed!.Members, Has.Count.EqualTo(2));
        });
    }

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

    /// <summary>
    /// The leader switches PvP, or a player with no party. Nobody does in a job's party. On is at once, off takes
    /// its time, and neither leaving nor joining a party with it off gets a player out sooner.
    /// </summary>
    [Test]
    public async Task TheLeaderSwitchesPvpAndOffTakesItsTime()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        EntityUid leader = default, member = default, loner = default, adventurer = default;
        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var factions = SEntMan.System<CFFactionSystem>();
            var meta = SEntMan.System<MetaDataSystem>();
            leader = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 0));
            member = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 0));
            loner = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(0, 1));
            adventurer = SEntMan.SpawnAttachedTo("CFPartyMenuTestPlayer", map.Local(1, 1));
            meta.SetEntityName(leader, "Edda Pvptest");
            meta.SetEntityName(member, "Finn Pvptest");
            meta.SetEntityName(loner, "Gera Pvptest");
            meta.SetEntityName(adventurer, "Hale Pvptest");

            party.Join(adventurer, "Adventurers");
            Assert.That(menu.NewParty(leader, "Pvptest Wolves", out _), Is.True);
            Assert.That(menu.Invite(leader, "Finn Pvptest", out _), Is.True);
            Assert.That(menu.Answer(member, leader, true, out _), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(menu.SetPvp(adventurer, true, out _), Is.False, "Always off in a job's party.");
                Assert.That(menu.BuildState(adventurer).CanSetPvp, Is.False);
                Assert.That(menu.BuildState(adventurer).PvpHint, Is.Not.Empty);
                Assert.That(menu.SetPvp(member, true, out _), Is.False, "Only the leader switches it.");
                Assert.That(menu.BuildState(member).CanSetPvp, Is.False);
                Assert.That(menu.BuildState(leader).CanSetPvp, Is.True);
                Assert.That(menu.BuildState(loner).CanSetPvp, Is.True, "With no party, the switch is your own.");
                Assert.That(menu.SetPvp(leader, false, out _), Is.False, "It is off already.");
            });

            Assert.That(menu.SetPvp(leader, true, out _), Is.True);
            Assert.That(menu.SetPvp(loner, true, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(menu.BuildState(member).Pvp, Is.True, "On for the whole party.");
                Assert.That(factions.CanHarm(loner, member), Is.True);
                Assert.That(factions.CanHarm(member, loner), Is.True);
                Assert.That(factions.CanHarm(leader, member), Is.False);
                Assert.That(factions.CanHarm(loner, adventurer), Is.False);
                Assert.That(menu.SetPvp(leader, true, out _), Is.False, "It is on already.");
            });

            // An invite from a party with PvP off is no way out, and the invite is kept for later.
            Assert.That(menu.Invite(adventurer, "Gera Pvptest", out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(menu.Answer(loner, adventurer, true, out _), Is.False);
                Assert.That(party.PartyOf(loner), Is.Empty);
                Assert.That(menu.BuildState(loner).Invites, Has.Count.EqualTo(1));
            });

            Assert.That(menu.SetPvp(leader, false, out _), Is.True);
            var state = menu.BuildState(member);
            Assert.Multiple(() =>
            {
                Assert.That(state.Pvp, Is.True, "Still on while it counts down.");
                Assert.That(state.PvpOffIn, Is.InRange(1, CFPartyRules.PvpOffSeconds));
                Assert.That(factions.CanHarm(loner, member), Is.True);
                Assert.That(menu.SetPvp(leader, false, out _), Is.False, "It is turning off already.");
            });

            // Asking for on again keeps it on.
            Assert.That(menu.SetPvp(leader, true, out _), Is.True);
            Assert.That(menu.BuildState(member).PvpOffIn, Is.Zero);

            // A member who leaves while it turns off takes the countdown along.
            Assert.That(menu.SetPvp(leader, false, out _), Is.True);
            Assert.That(menu.Remove(member, member, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(party.PartyOf(member), Is.Empty);
                Assert.That(factions.CanHarm(loner, member), Is.True);
            });

            // Do not wait the half minute out.
            foreach (var uid in new[] { leader, member })
            {
                var comp = SEntMan.GetComponent<CFPartyComponent>(uid);
                comp.PvpOffAt = TimeSpan.FromTicks(1);
            }
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            var factions = SEntMan.System<CFFactionSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(party.Pvp(leader), Is.False);
                Assert.That(party.Pvp(member), Is.False);
                Assert.That(party.PartyOf(leader), Is.EqualTo("Pvptest Wolves"), "The party itself is untouched.");
                Assert.That(factions.CanHarm(loner, member), Is.False);
                Assert.That(factions.CanHarm(loner, leader), Is.False);
                Assert.That(menu.BuildState(leader).Pvp, Is.False);
            });

            // With it off, the invite from before can be taken.
            Assert.That(menu.SetPvp(loner, false, out _), Is.True);
            SEntMan.GetComponent<CFPartyComponent>(loner).PvpOffAt = TimeSpan.FromTicks(1);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var menu = SEntMan.System<CFPartyMenuServerSystem>();
            var party = SEntMan.System<CFPartySystem>();
            Assert.That(menu.Answer(loner, adventurer, true, out _), Is.True);
            Assert.That(party.PartyOf(loner), Is.EqualTo("Adventurers"));
        });
    }
}
