using Content.IntegrationTests.Fixtures;
using Content.Shared.Station.Systems;
using Content.Shared.CF.Character;
using Content.Shared.CF.Shop;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A character who has Bargain Hunter from the start is 2 gp richer.</summary>
[TestFixture]
public sealed class CFBargainHunterPurseTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: cfBackground
  id: CFPurseTestHaggler
  name: cf-background-acrobat
  description: cf-background-description-acrobat
  skillFeats: [ CFBargainHunter ]
";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task StartsWithTwoMoreGold()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            int Purse(string background)
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                    .WithCFBuild(new CFCharacterBuildData { Class = "Fighter", Background = background });
                var mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.Local(0, 0), "CFAdventurer", profile, null);
                var spawned = new PlayerSpawnCompleteEvent(mob, ServerSession!, "CFAdventurer", false, true, 0, EntityUid.Invalid, profile);
                SEntMan.EventBus.RaiseLocalEvent(mob, spawned, true);
                return SEntMan.System<CFWalletSystem>().Carried(mob);
            }

            Assert.That(Purse("CFPurseTestHaggler"), Is.EqualTo(Purse("cf-background-acrobat") + 200));
        });
    }
}
