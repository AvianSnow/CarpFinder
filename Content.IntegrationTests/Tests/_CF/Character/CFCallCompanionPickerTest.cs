using System.Linq;
using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Shared.Alert;
using Content.Shared.CF.Character;
using Content.Shared.CF.Companions;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>A player clicks the button, the window opens on their screen, and what they choose appears.</summary>
[TestFixture]
[TestOf(typeof(CFCompanionCallSystem))]
public sealed class CFCallCompanionPickerTest : GameTest
{
    private static readonly ProtoId<AlertPrototype> Alert = "CFCallCompanion";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ClickingTheButtonAsksAndTheAnswerAppears()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 3, 2));
        EntityUid hero = default;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("MobHuman", map.Local(0, 0));
            var build = new CFCharacterBuildData { Class = "Ranger", ClassFeat = "CFAnimalCompanionRanger" };
            SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, hero);
            SEntMan.System<CFCompanionCallSystem>().Refresh(hero);
        });
        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var alerts = CEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(CEntMan.GetEntity(SEntMan.GetNetEntity(hero)), Alert));
            CEntMan.RaisePredictiveEvent(new ClickAlertEvent(Alert));
        });
        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var window = ui.WindowRoot.Children.OfType<PetEditPopup>().SingleOrDefault();
            Assert.That(window, Is.Not.Null, "The window opened.");
            Assert.That(window!.SpeciesCount, Is.GreaterThan(20));
            window.Choose("CFPetWolf", "Fang");
        });
        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var pet = SEntMan.System<CFCompanionCallSystem>().Body(hero, CFPetKind.Companion);
            Assert.That(pet, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<CFCompanionComponent>(pet!.Value).PetId, Is.EqualTo("CFPetWolf"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(pet.Value).EntityName, Is.EqualTo("Fang"));
        });
    }
}
