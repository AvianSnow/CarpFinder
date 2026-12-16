using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Quests;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>Every quest object a player has to find draws a sprite that loads, with the state it names.</summary>
[TestFixture]
[TestOf(typeof(CFQuestBoardSystem))]
public sealed class CFQuestObjectSpriteTest : GameTest
{
    private const string Base = "CFQuestObjectiveBase";

    [Test]
    public async Task EveryQuestObjectHasItsSprite()
    {
        var ids = new List<string>();
        foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (!proto.Abstract && DescendsFrom(proto.ID))
                ids.Add(proto.ID);
        }

        Assert.That(ids, Does.Contain("CFQuestWaystone"));

        var problems = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var id in ids)
            {
                var uid = CEntMan.Spawn(id, MapCoordinates.Nullspace);
                if (!CEntMan.TryGetComponent(uid, out SpriteComponent sprite))
                {
                    problems.Add($"{id} has no sprite.");
                }
                else
                {
                    var drawn = false;
                    foreach (var layer in sprite.AllLayers)
                    {
                        if (!layer.Visible || !layer.RsiState.IsValid)
                            continue;

                        if (layer.ActualRsi is not { } rsi)
                            problems.Add($"{id}'s sprite did not load.");
                        else if (!rsi.TryGetState(layer.RsiState, out _))
                            problems.Add($"{id} has no state {layer.RsiState.Name}.");
                        else
                            drawn = true;
                    }

                    if (!drawn)
                        problems.Add($"{id} draws nothing.");
                }

                CEntMan.DeleteEntity(uid);
            }
        });

        Assert.That(problems, Is.Empty);
    }

    private bool DescendsFrom(string id)
    {
        foreach (var (parent, _) in SProtoMan.EnumerateAllParents<EntityPrototype>(id))
        {
            if (parent == Base)
                return true;
        }

        return false;
    }
}
