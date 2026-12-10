using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.CF.Preferences;
using Content.Server.Preferences.Managers;
using Content.Shared.CF.Preferences;
using Content.Shared.Preferences;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A player who joins for the first time starts with a random premade hero, ready to join a round.</summary>
[TestFixture]
[TestOf(typeof(CFNewAccountProfile))]
public sealed class CFNewAccountProfileTest : GameTest
{
    // A fresh server, so the test player has never saved a character.
    public override PoolSettings PoolSettings => new() { Connected = true, InLobby = true, Fresh = true };

    [SidedDependency(Side.Server)] private IServerPreferencesManager _prefs = null!;

    [Test]
    public async Task ANewPlayerStartsAsAPremadeHero()
    {
        Assume.That(Client.User, Is.Not.Null);
        var user = Client.User!.Value;

        await PoolManager.WaitUntil(Server, () => _prefs.TryGetCachedPreferences(user, out _), maxTicks: 120);

        HumanoidCharacterProfile profile = null;
        string[] heroes = default!;
        string[] missing = default!;
        await Server.WaitPost(() =>
        {
            var prefs = _prefs.GetPreferences(user);
            profile = prefs.Characters.Values.OfType<HumanoidCharacterProfile>().FirstOrDefault();
            heroes = CFPremadeHeroes.All(Server.ProtoMan).Select(hero => hero.CharacterName).ToArray();
            missing = profile == null
                ? new[] { "no profile" }
                : CFCharacterRequirements.Missing(Server.ProtoMan, profile).Select(m => m.ToString()).ToArray();
        });

        Assert.That(profile, Is.Not.Null, "The new player has a character.");
        Assert.That(heroes, Does.Contain(profile!.Name), "It is one of the premade heroes.");
        Assert.That(missing, Is.Empty, "It can join a round without visiting the builder.");
    }
}
