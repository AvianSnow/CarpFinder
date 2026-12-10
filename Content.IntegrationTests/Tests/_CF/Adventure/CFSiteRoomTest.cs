using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Adventure.Generation;
using Robust.Client.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>The room kinds' data, as a client draws it.</summary>
[TestFixture]
[TestOf(typeof(CFRoomDresser))]
public sealed class CFSiteRoomTest : GameTest
{
    /// <summary>
    /// What the dresser turns (a thing with <c>facing</c>, and what is set beside a table) must have a sprite with four
    /// directions. A sprite with one direction is turned as a picture, so a bed would lie on its side. <c>noRot</c> is
    /// fine: the frame still follows the rotation, only the picture is not turned.
    /// </summary>
    [Test]
    public async Task WhatIsTurnedHasASpriteForEachWay()
    {
        var turned = new SortedSet<string>();
        foreach (var kind in SProtoMan.EnumeratePrototypes<CFSiteRoomPrototype>())
        {
            foreach (var item in kind.Items)
            {
                if (item.Facing != CFRoomFacing.None)
                    turned.UnionWith(item.Entities.Select(e => e.Id));

                turned.UnionWith(item.Beside.Select(e => e.Id));
            }
        }

        Assert.That(turned, Is.Not.Empty, "Some room kind turns its furniture.");

        var problems = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var id in turned)
            {
                var uid = CEntMan.Spawn(id, MapCoordinates.Nullspace);
                if (!CEntMan.TryGetComponent(uid, out SpriteComponent sprite))
                {
                    problems.Add($"{id} has no sprite.");
                }
                else
                {
                    foreach (var layer in sprite.AllLayers)
                    {
                        if (!layer.Visible || !layer.RsiState.IsValid || layer.ActualRsi is not { } rsi)
                            continue;

                        if (!rsi.TryGetState(layer.RsiState, out var state))
                            problems.Add($"{id} has no state {layer.RsiState.Name}.");
                        else if (state.RsiDirections != RsiDirectionType.Dir4)
                            problems.Add($"{id}'s state {layer.RsiState.Name} has {state.RsiDirections}, not four directions.");
                    }
                }

                CEntMan.DeleteEntity(uid);
            }
        });

        Assert.That(problems, Is.Empty);
    }
}
