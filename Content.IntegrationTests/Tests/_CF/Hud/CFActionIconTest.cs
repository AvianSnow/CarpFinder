using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Hud;

/// <summary>
/// Every CarpFinder action's icon is a state that exists in its sheet. A sheet whose meta.json does not list a
/// picture, or does not parse, shows the error sprite on the HUD.
/// </summary>
[TestFixture]
public sealed class CFActionIconTest : GameTest
{
    [Test]
    public async Task EveryActionIconExists()
    {
        await Client.WaitAssertion(() =>
        {
            var missing = new List<string>();
            var checkedAny = false;
            foreach (var proto in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.ID.StartsWith("CF")
                    || !proto.Components.ContainsKey("Action") || !proto.Components.ContainsKey("Sprite"))
                {
                    continue;
                }

                var action = CEntMan.Spawn(proto.ID, MapCoordinates.Nullspace);
                var sprite = CEntMan.GetComponent<SpriteComponent>(action);
                foreach (var layer in sprite.AllLayers.Where(l => l.RsiState.IsValid))
                {
                    checkedAny = true;
                    if (layer.ActualRsi is not { } rsi || !rsi.TryGetState(layer.RsiState, out _))
                        missing.Add($"{proto.ID}: {layer.ActualRsi?.Path.ToString() ?? "no sheet"} {layer.RsiState.Name}");
                }

                CEntMan.DeleteEntity(action);
            }

            Assert.That(checkedAny);
            Assert.That(missing, Is.Empty, string.Join("\n", missing));
        });
    }
}
