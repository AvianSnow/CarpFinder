using System.Linq;
using Content.Client.CF.Hud;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Chat;

[TestFixture]
[TestOf(typeof(SharedChatSystem))]
public sealed class CFEmoteTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly string[] Emotes =
    {
        "CFYip", "CFMew", "CFMeow", "CFPurr", "CFTrill", "CFMarr", "CFWurble", "CFScree", "CFCall", "CFSquawk",
        "CFLurr", "CFLiss", "CFRattle", "CFBubble", "CFPop", "CFSquee", "CFSnort", "CFStomp", "CFGlub", "CFHum",
        "CFArf", "CFDrool",
        "Weh", "Hew", "Snore",
        "Squish", "Chitter", "Squeak", "Click", "Hiss", "Bark", "Snarl", "Whine", "Howl", "Growl", "Caw", "Thump",
        "Chirp", "Flap",
    };

    [Test]
    public async Task EveryoneCanUseThem()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var chat = SEntMan.System<SharedChatSystem>();
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            Assert.Multiple(() =>
            {
                foreach (var id in Emotes)
                {
                    var emote = SProtoMan.Index<EmotePrototype>(new ProtoId<EmotePrototype>(id));
                    Assert.That(emote.ChatTriggers, Is.Not.Empty, $"{id}");
                    Assert.That(chat.AllowedToUseEmote(human, emote), Is.True, $"{id}");
                }
            });
        });
    }

    [Test]
    public async Task EveryVoiceHasASoundForThem()
    {
        await Server.WaitAssertion(() =>
        {
            var shared = SProtoMan.Index(new ProtoId<EmoteSoundsPrototype>("CFSharedEmotes"));
            var resources = Server.ResolveDependency<IResourceManager>();
            var voices = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().SelectMany(species => species.Voices).Distinct();
            Assert.Multiple(() =>
            {
                foreach (var voice in voices)
                {
                    var set = SProtoMan.Index(voice);
                    foreach (var id in Emotes)
                    {
                        Assert.That(set.Sounds.ContainsKey(id) || shared.Sounds.ContainsKey(id), Is.True, $"{voice} {id}");
                    }
                }

                foreach (var (id, sound) in shared.Sounds)
                {
                    var files = sound switch
                    {
                        Robust.Shared.Audio.SoundPathSpecifier path => new[] { path.Path },
                        Robust.Shared.Audio.SoundCollectionSpecifier collection => SProtoMan
                            .Index<Robust.Shared.Audio.SoundCollectionPrototype>(collection.Collection!)
                            .PickFiles.ToArray(),
                        _ => System.Array.Empty<Robust.Shared.Utility.ResPath>(),
                    };
                    Assert.That(files.Length, Is.GreaterThan(0), $"{id}");
                    foreach (var file in files)
                    {
                        Assert.That(resources.ContentFileExists(file), Is.True, $"{id} {file}");
                    }
                }
            });
        });
    }

    [Test]
    public async Task TheWheelSortsThem()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Check(CFEmoteSection.Vocal, "Scream", "Snore", "Weh", "Hew", "Gasp");
                Check(CFEmoteSection.Beast, "CFMeow", "Bark");
                Check(CFEmoteSection.Critter, "CFLiss", "Hiss");
                Check(CFEmoteSection.Gesture, "Clap", "CFStomp", "Blink");
                Check(CFEmoteSection.None, "DefaultDeathgasp", "CatMeow");
            });

            void Check(CFEmoteSection section, params string[] ids)
            {
                foreach (var id in ids)
                {
                    var emote = SProtoMan.Index<EmotePrototype>(new ProtoId<EmotePrototype>(id));
                    Assert.That(CFRadialMenu.SectionOf(emote), Is.EqualTo(section), $"{id}");
                }
            }
        });
    }

    [Test]
    public async Task NoBorgMeows()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var borg = SEntMan.SpawnAttachedTo("PlayerBorgBattery", map.Local(0, 0));
            var meow = SProtoMan.Index<EmotePrototype>(new ProtoId<EmotePrototype>("CFMeow"));
            Assert.That(SEntMan.System<SharedChatSystem>().AllowedToUseEmote(borg, meow), Is.False);
        });
    }
}
