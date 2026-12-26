using System.Linq;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Robust.Client.State;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>What the lobby does as a player joins, which an old laptop has to get through before it answers again.</summary>
[TestFixture]
[TestOf(typeof(LobbyUIController))]
public sealed class CFLobbyJoinTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true, Dirty = true };

    [Test]
    public async Task TheCharacterEditorIsBuiltWhenItIsOpened()
    {
        var controller = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        LobbyGui lobby = null!;
        await Client.WaitAssertion(() =>
        {
            lobby = ((LobbyState) Client.ResolveDependency<IStateManager>().CurrentState).Lobby!;
            Assert.That(lobby.CharacterSetupState.ChildCount, Is.Zero, "Joining the lobby builds no character editor.");
            Assert.That(lobby.CharacterPreview.ProfilePreviewSpriteView.PreviewDummy, Is.Not.EqualTo(default(Robust.Shared.GameObjects.EntityUid)), "The character card is filled in all the same.");

            controller.OpenCharacterSetupWindow();
        });
        await Client.WaitRunTicks(1);

        await Client.WaitAssertion(() =>
        {
            controller.CloseCharacterSetupWindow();
            Assert.That(lobby.CharacterSetupState.Children.OfType<CharacterSetupGui>().Count(), Is.EqualTo(1),
                "Opened once, the editor waits in the lobby to open again at once.");
        });
    }
}
