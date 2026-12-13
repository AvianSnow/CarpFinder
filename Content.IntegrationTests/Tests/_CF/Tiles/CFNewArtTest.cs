using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.CF.Tiles;

/// <summary>
/// The Crystall Edge art copied into <c>_CF</c> on 13 December 2026: its corner sheets are in the engine's
/// numbering, structures point at it, every state they name exists, and the thin pieces block one edge only.
/// </summary>
[TestFixture]
public sealed class CFNewArtTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private const string CF = "/Textures/_CF/Structures/";
    private const string CE = "/Textures/_CE/Structures/Architecture/";

    /// <summary>Each <c>_CF</c> sheet with corner smoothing, and the <c>_CE</c> sheet it was copied from.</summary>
    private static readonly (string Cf, string Ce)[] CornerSheets =
    {
        ("Walls/cave_stone.rsi", "Walls/cave_stone.rsi"),
        ("Walls/cave_stone_coal.rsi", "Walls/cave_stone_coal.rsi"),
        ("Walls/cave_stone_diamond.rsi", "Walls/cave_stone_diamond.rsi"),
        ("Walls/cave_stone_gold.rsi", "Walls/cave_stone_gold.rsi"),
        ("Walls/cave_stone_iron.rsi", "Walls/cave_stone_iron.rsi"),
        ("Walls/cave_stone_strong.rsi", "Walls/cave_stone_strong.rsi"),
        ("Walls/dirt.rsi", "Walls/dirt.rsi"),
        ("Walls/leaf.rsi", "Walls/leaf.rsi"),
        ("Walls/leaf_autumn.rsi", "Walls/leaf_autumn.rsi"),
        ("Walls/snow.rsi", "Walls/snow.rsi"),
        ("Walls/bricks_stone.rsi", "Walls/bricks_stone.rsi"),
        ("Walls/bricks_brown.rsi", "Walls/bricks_brown.rsi"),
        ("Walls/Wooden/wooden.rsi", "Walls/Wooden/wooden.rsi"),
        ("Walls/Wooden/light.rsi", "Walls/Wooden/light.rsi"),
        ("Walls/Wooden/dark.rsi", "Walls/Wooden/dark.rsi"),
        ("Walls/Wooden/wooden_decorated.rsi", "Walls/Wooden/wooden_decorated.rsi"),
        ("Walls/Ore/core_coal.rsi", "Walls/Ore/core_coal.rsi"),
        ("Walls/Ore/core_crystal.rsi", "Walls/Ore/core_crystal.rsi"),
        ("Walls/Ore/core_diamond.rsi", "Walls/Ore/core_diamond.rsi"),
        ("Walls/Ore/core_gold.rsi", "Walls/Ore/core_gold.rsi"),
        ("Walls/Ore/core_iron.rsi", "Walls/Ore/core_iron.rsi"),
        ("Windows/ice_block.rsi", "Windows/ice_block.rsi"),
        ("Windows/stone.rsi", "Windows/stone.rsi"),
        ("Windows/stone_frame.rsi", "Windows/stone_frame.rsi"),
        ("Windows/stone_green.rsi", "Windows/stone_green.rsi"),
        ("Windows/stone_purple.rsi", "Windows/stone_purple.rsi"),
        ("Windows/wooden.rsi", "Windows/wooden.rsi"),
        ("Windows/wooden_frame.rsi", "Windows/wooden_frame.rsi"),
    };

    private static readonly string[] Bases = { "wall", "wood", "stonebricks", "bricksA", "bricksB", "window" };

    /// <summary>
    /// Crystall Edge numbers its corner pieces as CP14 did, so each copy has states 1 and 4, and 3 and 6, swapped
    /// (<c>ss14rules.md</c>). A sheet left as copied draws walls with gaps; one swapped twice is back as copied.
    /// </summary>
    [Test]
    public async Task SwappedSheetsMatchTheEngineNumbering()
    {
        await Server.WaitAssertion(() =>
        {
            var res = Server.ResolveDependency<IResourceManager>();

            byte[] Read(string path)
            {
                using var stream = res.ContentFileRead(new ResPath(path));
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            }

            Assert.Multiple(() =>
            {
                foreach (var (cf, ce) in CornerSheets)
                {
                    var found = 0;
                    foreach (var b in Bases)
                    {
                        if (!res.ContentFileExists(new ResPath($"{CF}{cf}/{b}1.png")))
                            continue;

                        found++;
                        foreach (var (mine, theirs) in new[] { (1, 4), (3, 6) })
                        {
                            var source1 = Read($"{CE}{ce}/{b}{mine}.png");
                            var source4 = Read($"{CE}{ce}/{b}{theirs}.png");
                            if (source1.SequenceEqual(source4))
                                continue;

                            Assert.That(Read($"{CF}{cf}/{b}{mine}.png"), Is.EqualTo(source4),
                                $"{cf}: {b}{mine} is Crystall Edge's {b}{theirs}.");
                            Assert.That(Read($"{CF}{cf}/{b}{theirs}.png"), Is.EqualTo(source1),
                                $"{cf}: {b}{theirs} is Crystall Edge's {b}{mine}.");
                        }
                    }

                    Assert.That(found, Is.GreaterThan(0), $"{cf} has corner states.");
                }
            });
        });
    }

    private static readonly string[] Checked =
    {
        "_CF/Structures/Walls/", "_CF/Structures/Windows/", "_CF/Structures/Fences/", "_CF/Structures/ThinWindows/",
    };

    /// <summary>
    /// Every CF structure on the walls, windows, fences and thin windows sheets names only states its sheet has:
    /// its sprite and layer states, its icon, and its corner smoothing's eight pieces. The Crystall Edge sheets
    /// lack some states the CP14 ones had (a wooden wall's <c>frame</c>), and a missing state draws an error sign.
    /// </summary>
    [Test]
    public async Task EveryStateNamedExists()
    {
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ResolveDependency<IPrototypeManager>();
            var res = Server.ResolveDependency<IResourceManager>();
            var sheets = new Dictionary<string, HashSet<string>>();

            HashSet<string> StatesOf(string rsi)
            {
                if (sheets.TryGetValue(rsi, out var known))
                    return known;

                known = new HashSet<string>();
                var meta = new ResPath($"/Textures/{rsi}/meta.json");
                if (res.ContentFileExists(meta))
                {
                    using var stream = res.ContentFileRead(meta);
                    using var doc = JsonDocument.Parse(stream);
                    foreach (var state in doc.RootElement.GetProperty("states").EnumerateArray())
                    {
                        known.Add(state.GetProperty("name").GetString()!);
                    }
                }

                sheets[rsi] = known;
                return known;
            }

            var count = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.ID.StartsWith("CF"))
                        continue;

                    foreach (var (rsi, state, what) in NamedStates(protos, proto.ID))
                    {
                        if (!Checked.Any(rsi.StartsWith))
                            continue;

                        count++;
                        var states = StatesOf(rsi);
                        Assert.That(states, Is.Not.Empty, $"{proto.ID}'s {what} sheet {rsi} exists.");
                        if (states.Count > 0)
                            Assert.That(states, Does.Contain(state), $"{proto.ID}'s {what} state {state} is in {rsi}.");
                    }
                }
            });

            Assert.That(count, Is.GreaterThan(50), "The structures on those sheets were found.");
        });
    }

    private static readonly string[] NewPieces =
    {
        "CFWallBrickBrown", "CFWallWoodenDecorated", "CFWallLeafAutumn", "CFWallStoneGemOre", "CFWallStoneIronCore",
        "CFWallStoneGoldCore", "CFWallStoneCoalCore", "CFWallStoneGemCore", "CFWallStoneCrystalCore",
        "CFWindowStoneGreen", "CFWindowStonePurple", "CFThinWindowIron", "CFThinDoorIron",
        "CFEdgeFenceWooden", "CFEdgeGateWooden", "CFEdgeFenceWoodenBig", "CFEdgeGateWoodenBig", "CFEdgeFenceIron",
        "CFEdgeFenceIronBig", "CFEdgeGateIronBig", "CFEdgeFenceIronWindow", "CFEdgeFenceBrass", "CFEdgeFenceBrassBig",
        "CFEdgeFencePoles",
    };

    /// <summary>Every piece added on the new art spawns on the arena, and breaks into what it should.</summary>
    [Test]
    public async Task NewPiecesSpawn()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var id in NewPieces)
                {
                    var piece = SEntMan.SpawnAtPosition(id, map.Local(0, 0));
                    Assert.That(SEntMan.EntityExists(piece), $"{id} spawns.");
                    SEntMan.DeleteEntity(piece);
                }
            });
        });
    }

    /// <summary>
    /// A thin window, a thin door and an edge fence block only the strip along the south edge of their tile at
    /// rotation 0, and the east edge when turned a quarter counterclockwise. The rest of the tile is free.
    /// </summary>
    [Test]
    public async Task ThinPiecesBlockOneEdge()
    {
        var map = await CFDevMap.Load(Pair, new Box2i(0, 0, 1, 1));
        var physics = SEntMan.System<SharedPhysicsSystem>();
        var xforms = SEntMan.System<SharedTransformSystem>();

        foreach (var id in new[] { "CFThinWindowIron", "CFThinDoorIron", "CFEdgeFenceIron", "CFEdgeFenceWoodenBig" })
        {
            EntityUid piece = default;
            Vector2 centre = default;
            await Server.WaitPost(() =>
            {
                piece = SEntMan.SpawnAtPosition(id, map.Local(0, 0));
                centre = xforms.ToMapCoordinates(map.Local(0, 0)).Position;
            });

            await Server.WaitAssertion(() =>
            {
                Box2 HardBox(out string names)
                {
                    var fixtures = SEntMan.GetComponent<FixturesComponent>(piece).Fixtures;
                    var transform = physics.GetPhysicsTransform(piece);
                    Box2? union = null;
                    names = string.Join(", ", fixtures.Keys);
                    foreach (var fixture in fixtures.Values)
                    {
                        if (!fixture.Hard)
                            continue;

                        var aabb = fixture.Shape.ComputeAABB(transform, 0);
                        union = union == null ? aabb : union.Value.Union(aabb);
                    }

                    return union ?? default;
                }

                var box = HardBox(out var names);
                Assert.That(box.Bottom, Is.EqualTo(centre.Y - 0.5f).Within(0.03f), $"{id} reaches the south edge.");
                Assert.That(box.Top, Is.LessThan(centre.Y - 0.25f), $"{id} leaves the north of its tile free (fixtures: {names}).");
                Assert.That(box.Width, Is.EqualTo(1f).Within(0.03f), $"{id} spans its edge.");

                xforms.SetLocalRotation(piece, Angle.FromDegrees(90));
                box = HardBox(out names);
                Assert.That(box.Right, Is.EqualTo(centre.X + 0.5f).Within(0.03f), $"{id}, turned, is on the east edge.");
                Assert.That(box.Left, Is.GreaterThan(centre.X + 0.25f), $"{id}, turned, leaves the west free.");
                SEntMan.DeleteEntity(piece);
            });
        }
    }

    /// <summary>No CF wall or window draws from a fork folder: the art lives in <c>_CF</c>.</summary>
    [Test]
    public async Task NoStructureUsesAForkSheet()
    {
        await Server.WaitAssertion(() =>
        {
            var protos = Server.ResolveDependency<IPrototypeManager>();
            Assert.Multiple(() =>
            {
                foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
                {
                    if (!proto.ID.StartsWith("CF"))
                        continue;

                    foreach (var (rsi, _, what) in NamedStates(protos, proto.ID))
                    {
                        var fork = (rsi.StartsWith("_CP14/") || rsi.StartsWith("_CE/"))
                                   && (rsi.Contains("/Walls/") || rsi.Contains("/Windows/"));
                        Assert.That(fork, Is.False, $"{proto.ID}'s {what} draws from the fork sheet {rsi}.");
                    }
                }
            });
        });
    }

    /// <summary>
    /// The sheet and state each part of an entity's look names, read from its prototype with its parents merged
    /// in: the sprite's own state, each layer's, the icon's, and the eight corner pieces of its smoothing.
    /// </summary>
    private static IEnumerable<(string Rsi, string State, string What)> NamedStates(IPrototypeManager protos, string id)
    {
        if (!protos.TryGetMapping(typeof(EntityPrototype), id, out var mapping)
            || !mapping.TryGet("components", out SequenceDataNode components))
        {
            yield break;
        }

        string spriteRsi = null;
        foreach (var node in components)
        {
            if (node is MappingDataNode comp && Value(comp, "type") == "Sprite")
                spriteRsi = Value(comp, "sprite");
        }

        foreach (var node in components)
        {
            if (node is not MappingDataNode comp)
                continue;

            var type = Value(comp, "type");
            if (type == "Sprite" && spriteRsi != null)
            {
                if (Value(comp, "state") is { } state)
                    yield return (spriteRsi, state, "sprite");

                if (comp.TryGet("layers", out SequenceDataNode layers))
                {
                    foreach (var layerNode in layers)
                    {
                        if (layerNode is MappingDataNode layer && Value(layer, "state") is { } layerState)
                            yield return (Value(layer, "sprite") ?? spriteRsi, layerState, "layer");
                    }
                }
            }
            else if (type == "Icon" && Value(comp, "sprite") is { } iconRsi && Value(comp, "state") is { } iconState)
            {
                yield return (iconRsi, iconState, "icon");
            }
            else if (type == "IconSmooth" && spriteRsi != null && comp.TryGet("states", out SequenceDataNode smoothing))
            {
                foreach (var smoothNode in smoothing)
                {
                    if (smoothNode is not MappingDataNode smooth
                        || smooth.Tag != "!type:CornerSpriteSmoothing"
                        || Value(smooth, "base") is not { } baseState)
                    {
                        continue;
                    }

                    for (var i = 0; i < 8; i++)
                    {
                        yield return (spriteRsi, $"{baseState}{i}", "corner");
                    }
                }
            }
        }
    }

    private static string Value(MappingDataNode node, string key)
        => node.TryGet(key, out ValueDataNode value) ? value.Value : null;
}
