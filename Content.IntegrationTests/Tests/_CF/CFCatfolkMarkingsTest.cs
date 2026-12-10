using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF;

/// <summary>
/// The humanoid catfolk and the Tajaran sprite take cat ears and a tail, as Felionoid and Carcat do.
/// </summary>
[TestFixture]
public sealed class CFCatfolkMarkingsTest : GameTest
{
    private static readonly ProtoId<OrganCategoryPrototype> Head = "Head";
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";

    [Test]
    [TestCase("CF-Catfolk")]
    [TestCase("CF-Catfolk-Tajaran")]
    public async Task TheBodyTakesCatEarsAndATail(string species)
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var markings = server.ResolveDependency<MarkingManager>();
            var data = markings.GetMarkingData(new ProtoId<SpeciesPrototype>(species));

            Assert.That(data, Does.ContainKey(Head));
            Assert.That(data, Does.ContainKey(Torso));
            var head = data[Head];
            var torso = data[Torso];
            Assert.That(head.Layers, Does.Contain(HumanoidVisualLayers.HeadTop));
            Assert.That(head.Layers, Does.Contain(HumanoidVisualLayers.Hair), "the head still takes hair");
            Assert.That(torso.Layers, Does.Contain(HumanoidVisualLayers.Tail));

            var ears = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.HeadTop, head.Group, Sex.Female);
            Assert.That(ears.Keys, Does.Contain("CFCatfolkEars"));
            Assert.That(ears.Keys, Does.Contain("FelionoidEars"));

            var tails = markings.MarkingsByLayerAndGroupAndSex(HumanoidVisualLayers.Tail, torso.Group, Sex.Male);
            Assert.That(tails.Keys, Does.Contain("CFCatfolkTail"));
            Assert.That(tails.Keys, Does.Contain("FelionoidTail"));

            // A catfolk with nothing picked gets ears and a tail.
            var onHead = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            markings.EnsureValidLimits(onHead, head.Group, head.Layers, Color.Brown, Color.Green);
            Assert.That(onHead[HumanoidVisualLayers.HeadTop][0].MarkingId, Is.EqualTo("CFCatfolkEars"));

            var onTorso = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            markings.EnsureValidLimits(onTorso, torso.Group, torso.Layers, Color.Brown, Color.Green);
            Assert.That(onTorso[HumanoidVisualLayers.Tail][0].MarkingId, Is.EqualTo("CFCatfolkTail"));
        });
    }
}
