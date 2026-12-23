using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Languages;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Languages;

[TestFixture]
[TestOf(typeof(CFCharacterSpawnSystem))]
public sealed class CFLanguageGrantTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task NomadicHalflingAndEmissaryKeepOnlyCurrentLanguagesAcrossRebuilds()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2), avoidStructures: true);
        await Server.WaitAssertion(() =>
        {
            var hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var spawn = SEntMan.System<CFCharacterSpawnSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("CF-Halfling");
            var build = new CFCharacterBuildData
            {
                Heritage = "NomadicHalfling",
                Background = "cf-background-emissary",
                AncestryFreeBoosts = { CFAbility.Intelligence },
                Languages = { "Goblin" },
                OptionPicks =
                {
                    new CFOptionPick { Source = "NomadicHalfling", Slot = 0, Value = "Draconic" },
                    new CFOptionPick { Source = "NomadicHalfling", Slot = 1, Value = "Dwarven" },
                    new CFOptionPick { Source = "CFMultilingual", Slot = 0, Value = "Draconic" },
                    new CFOptionPick { Source = "CFMultilingual", Slot = 1, Value = "Elven" },
                },
            };

            void ApplyAndCheck(string step, params string[] extra)
            {
                spawn.ApplyBuild(hero, profile.WithCFBuild(build.Clone()));
                var known = SEntMan.GetComponent<CFLanguagesComponent>(hero).Known.Select(id => id.Id).ToArray();
                Assert.That(known, Is.Unique, step);
                Assert.That(known, Is.EquivalentTo(new[] { "Common", "Halfling", "Goblin" }.Concat(extra)), step);
            }

            ApplyAndCheck("First spawn", "Draconic", "Dwarven", "Elven");
            var languages = SEntMan.GetComponent<CFLanguagesComponent>(hero);
            languages.Speaking = "Draconic";
            ApplyAndCheck("Unchanged build", "Draconic", "Dwarven", "Elven");
            Assert.That(languages.Speaking?.Id, Is.EqualTo("Draconic"));

            build.OptionPicks[0].Value = "Gnomish";
            build.OptionPicks[3].Value = "Orcish";
            ApplyAndCheck("Only the feat still grants Draconic", "Gnomish", "Dwarven", "Draconic", "Orcish");

            // Leave stale picks in the profile so the server must check whether their source still applies.
            build.Heritage = "HillockHalfling";
            ApplyAndCheck("Changed heritage", "Draconic", "Orcish");
            Assert.That(languages.Speaking?.Id, Is.EqualTo("Draconic"));
            // This background trains Society, so the planned level-two Multilingual picks remain valid.
            build.Background = "cf-background-alkenstar-sojourner";
            build.SkillFeatLevel2 = "CFMultilingual";
            ApplyAndCheck("A future feat cannot replace the lost background languages");
            Assert.That(languages.Speaking, Is.Null);
            var planned = SEntMan.GetComponent<CFExperienceComponent>(hero).OptionPicks;
            Assert.That(planned.Where(pick => pick.Source == "CFMultilingual").Select(pick => pick.Value),
                Is.EquivalentTo(new[] { "Draconic", "Orcish" }));
            build.Heritage = "NomadicHalfling";
            ApplyAndCheck("Restored heritage only", "Gnomish", "Dwarven");
            build.SkillFeatLevel2 = null;
            build.Background = "cf-background-emissary";
            ApplyAndCheck("Restored both sources", "Gnomish", "Dwarven", "Draconic", "Orcish");
        });
    }
}
