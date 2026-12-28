using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.Chat.Systems;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Party;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.SendingStone;

/// <summary>Who hears a sending stone: the client's own chat history shows what its player got.</summary>
[TestFixture]
public sealed class CFSendingStoneTest : GameTest
{
    private const string Line = "Stand down friend";
    private const string Common = "; " + Line;
    private const string Party = ":p " + Line;

    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private CFDevMap _map = default!;
    private EntityUid _speaker;
    private EntityUid _listener;
    private EntityUid _speakerStone;
    private EntityUid _listenerStone;

    /// <summary>Two humans side by side, the player in the listener, and a stone lying by each.</summary>
    private async Task Setup(bool wear = true)
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitPost(() =>
        {
            _speaker = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
            _listener = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(1, 0));
            _speakerStone = SEntMan.SpawnAttachedTo("CFSendingStone", _map.Local(0, 0));
            _listenerStone = SEntMan.SpawnAttachedTo("CFSendingStone", _map.Local(1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _listener);
            if (!wear)
                return;

            Wear(_speaker, _speakerStone);
            Wear(_listener, _listenerStone);
        });
        await Pair.RunTicksSync(10);
    }

    private void Wear(EntityUid mob, EntityUid stone)
    {
        Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, stone, "ears", force: true), "It goes in the ear.");
    }

    /// <summary>The speaker says the line, and these are the radio lines the player's chat got from it.</summary>
    private async Task<List<ChatMessage>> Say(string line)
    {
        var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        await Server.WaitPost(() => SEntMan.System<ChatSystem>()
            .TrySendInGameICMessage(_speaker, line, InGameICChatType.Speak, false, ignoreActionBlocker: true));
        await Pair.RunTicksSync(10);

        return chat.History.Skip(before)
            .Select(entry => entry.Msg)
            .Where(message => message.Channel == ChatChannel.Radio)
            .ToList();
    }

    [Test]
    public async Task AWornStoneIsHeardFarAway()
    {
        await Setup();
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedMapSystem>().CreateMap(out var away);
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(_listener, new MapCoordinates(0, 0, away));
        });
        await Pair.RunTicksSync(10);

        var heard = await Say(Common);
        Assert.That(heard, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(heard[0].WrappedMessage, Does.Contain("friend"));
            Assert.That(heard[0].WrappedMessage, Does.Contain("Common"));
        });
    }

    [Test]
    public async Task ASpeakerHearsTheirOwnStone()
    {
        await Setup();
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Pair.Player!, _speaker));
        await Pair.RunTicksSync(10);

        Assert.That(await Say(Common), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task OnlyAWornStoneWorks()
    {
        await Setup(wear: false);

        // The speaker's stone is in a hand, the listener's is worn.
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_speaker, _speakerStone));
            Wear(_listener, _listenerStone);
        });
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Common), Is.Empty, "A stone in the speaker's hand sends nothing.");

        // The other way round.
        await Server.WaitPost(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryUnequip(_listener, "ears", force: true));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_listener, _listenerStone));
            Wear(_speaker, _speakerStone);
        });
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Common), Is.Empty, "A stone in the listener's hand hears nothing.");

        await Server.WaitPost(() => Wear(_listener, _listenerStone));
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Common), Has.Count.EqualTo(1), "Both worn.");

        await Server.WaitPost(() =>
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(_listener, "ears", force: true)));
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Common), Is.Empty, "Taken out, it stops at once.");
    }

    [Test]
    public async Task AForeignLanguageIsNonsense()
    {
        await Setup();
        CFLanguagesComponent hearing = default!;
        await Server.WaitPost(() =>
        {
            var speech = SEntMan.AddComponent<CFLanguagesComponent>(_speaker);
            speech.Known = new() { "Goblin" };
            speech.Speaking = "Goblin";
            hearing = SEntMan.AddComponent<CFLanguagesComponent>(_listener);
            hearing.Known = new() { "Common" };
        });

        var garbled = await Say(Common);
        Assert.That(garbled, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(garbled[0].Message, Does.Not.Contain("friend"));
            Assert.That(garbled[0].WrappedMessage, Does.Not.Contain("friend"));
            Assert.That(garbled[0].WrappedMessage, Does.Not.Contain("Goblin"));
        });

        await Server.WaitPost(() => hearing.Known.Add("Goblin"));
        var understood = await Say(Common);
        Assert.That(understood, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(understood[0].WrappedMessage, Does.Contain("friend"));
            Assert.That(understood[0].WrappedMessage, Does.Contain("Goblin"));
        });
    }

    [Test]
    public async Task AnAdminGhostHearsStones()
    {
        await Setup();
        await Server.WaitPost(() =>
        {
            var ghost = SEntMan.SpawnAttachedTo("AdminObserver", _map.Local(1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, ghost);
        });
        await Pair.RunTicksSync(10);

        Assert.That(await Say(Common), Has.Count.EqualTo(1));
    }

    private async Task Join(EntityUid mob, string party)
    {
        await Server.WaitPost(() => SEntMan.System<CFPartySystem>().Join(mob, party));
        await Pair.RunTicksSync(5);
    }

    [Test]
    public async Task ThePartyChannelStaysInTheParty()
    {
        await Setup();
        await Join(_speaker, "ThiefGuild");
        await Join(_listener, "ThiefGuild");
        var heard = await Say(Party);
        Assert.That(heard, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(heard[0].WrappedMessage, Does.Contain("friend"));
            Assert.That(heard[0].WrappedMessage, Does.Contain("Party"));
        });

        await Join(_listener, "Adventurers");
        Assert.That(await Say(Party), Is.Empty, "The listener has gone to another party.");
        Assert.That(await Say(Common), Has.Count.EqualTo(1), "Common is still for everyone.");

        await Join(_speaker, "Adventurers");
        Assert.That(await Say(Party), Has.Count.EqualTo(1), "The channel follows the speaker's party.");
    }

    [Test]
    public async Task NoPartyMeansNobodyHears()
    {
        await Setup();
        Assert.That(await Say(Party), Is.Empty);

        // Not even the speaker, who would think it had gone out.
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Pair.Player!, _speaker));
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Party), Is.Empty);

        await Join(_speaker, "ThiefGuild");
        Assert.That(await Say(Party), Has.Count.EqualTo(1), "In a party it works.");
    }

    [Test]
    public async Task ThePartyChannelNeedsAStone()
    {
        await Setup(wear: false);
        await Join(_speaker, "ThiefGuild");
        await Join(_listener, "ThiefGuild");
        await Server.WaitPost(() =>
        {
            Wear(_speaker, _speakerStone);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_listener, _listenerStone));
        });
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Party), Is.Empty);

        await Server.WaitPost(() => Wear(_listener, _listenerStone));
        await Pair.RunTicksSync(10);
        Assert.That(await Say(Party), Has.Count.EqualTo(1));
    }
}
