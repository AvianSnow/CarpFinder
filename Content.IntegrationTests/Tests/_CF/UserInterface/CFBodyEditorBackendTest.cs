using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Lobby.UI.Body;
using Content.Client.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.UserInterface;

/// <summary>
/// The Body tab's data over our organ markings: the part tree, a group per organ layer, and edits that go
/// through the markings model with its limits.
/// </summary>
[TestFixture]
[TestOf(typeof(CFOrganBodyEditorBackend))]
public sealed class CFBodyEditorBackendTest : GameTest
{
    [Test]
    public async Task AHumanBodyHasItsPartsAndHairSwapsInPlace()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var markings = Client.ResolveDependency<MarkingManager>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");

            var model = new MarkingsViewModel
            {
                OrganData = markings.GetMarkingData(profile.Species),
                OrganProfileData = markings.GetProfileData(profile.Species, profile.Sex, profile.Appearance.SkinColor, profile.Appearance.EyeColor),
                Markings = new(),
            };
            var skin = Color.White;
            var backend = new CFOrganBodyEditorBackend(prototypes, markings, Client.ResolveDependency<ILocalizationManager>(),
                model, () => profile, color => skin = color, _ => { });

            var root = backend.Root!;
            Assert.That(root.Id, Is.EqualTo("torso"));
            Assert.That(root.Children.Select(c => c.Id), Is.EquivalentTo(new[] { "head", "rarm", "larm", "rleg", "lleg" }));

            var head = root.Children.Single(c => c.Id == "head");
            var hair = backend.GetGroups(head).SingleOrDefault(g => g.Id.EndsWith($"|{HumanoidVisualLayers.Hair}"));
            Assert.That(hair, Is.Not.Null, "The head has a hair group.");
            Assert.That(hair!.Max, Is.EqualTo(1));

            var styles = backend.GetAvailable(hair).Take(2).ToList();
            Assert.That(styles, Has.Count.EqualTo(2), "A human has hair styles to pick.");

            backend.ToggleMarking(hair, styles[0]);
            Assert.That(backend.GetMarkings(hair).Select(m => m.MarkingId.Id), Is.EqualTo(new[] { styles[0].ID }));

            backend.ToggleMarking(hair, styles[1]);
            Assert.That(backend.GetMarkings(hair).Select(m => m.MarkingId.Id), Is.EqualTo(new[] { styles[1].ID }),
                "A full group swaps its marking out.");

            var layers = backend.GetLayers().Select(l => l.Key).ToList();
            var layerId = styles[1].Sprites[0].GetLayerID(styles[1].ID);
            Assert.That(layers, Does.Contain(layerId), "The preview can find the hair's sprite layer.");
            Assert.That(backend.GetLayers().First(l => Equals(l.Key, layerId)).Part.Id, Is.EqualTo("head"));

            var colors = backend.GetColors(head);
            Assert.That(colors[0].Id, Is.EqualTo(CFOrganBodyEditorBackend.SkinColor));
            Assert.That(colors.Any(c => c.Id == CFOrganBodyEditorBackend.EyeColor), "The head shows the eyes.");
            Assert.That(colors.Any(c => c.Id.Contains($"#{styles[1].ID}#")), "And the hair's colour.");

            backend.SetColor(CFOrganBodyEditorBackend.SkinColor, Color.Red);
            Assert.That(skin, Is.EqualTo(Color.Red), "Skin goes to the editor, which keeps it within the species.");

            backend.RemoveMarking(hair, styles[1].ID);
            Assert.That(backend.GetMarkings(hair), Is.Empty);
        });
    }
}
