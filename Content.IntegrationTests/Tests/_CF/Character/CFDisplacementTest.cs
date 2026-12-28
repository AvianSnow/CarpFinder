using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The clothing, eye and marking maps of our imported bodies (<c>.agent/port-scripts/displacements.py</c>). A map
/// naming a sprite or state that is not there draws the clothes unbent, with no error.
/// </summary>
[TestFixture]
public sealed class CFDisplacementTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    /// <summary>Bodies players reported, and the stock human and dwarf most ancestries use.</summary>
    private static readonly string[] FittedToCP14 =
    [
        "AppearanceHuman", "AppearanceDwarf", "CFAppearanceRodentia", "CFAppearanceGoblinGreen",
        "CFAppearanceKoboldAnimal", "CFAppearanceReptilian", "CFAppearanceHarpy", "CFAppearanceMothfolk",
    ];

    /// <summary>Bodies whose eyes are not on the stock eye row.</summary>
    private static readonly string[] MovedEyes =
    [
        "CFAppearanceRodentia", "CFAppearanceGoblinGreen", "CFAppearanceFelionoid", "CFAppearanceResomi",
        "CFAppearanceTajaran", "CFAppearanceVox",
    ];

    private static readonly ProtoId<OrganCategoryPrototype> Eyes = "Eyes";
    private static readonly ProtoId<MarkingsGroupPrototype> HarpyGroup = "CFHarpy";
    private static readonly EntProtoId HarpyArm = "OrganCFHarpyArmRight";

    private Dictionary<string, HashSet<string>> _states;

    private HashSet<string> States(IResourceManager resources, string rsi)
    {
        _states ??= new Dictionary<string, HashSet<string>>();
        if (_states.TryGetValue(rsi, out var known))
            return known;

        var found = new HashSet<string>();
        var meta = SpriteSpecifierSerializer.TextureRoot / rsi / "meta.json";
        if (resources.TryContentFileRead(meta, out var stream))
        {
            using (stream)
            using (var json = JsonDocument.Parse(stream))
            {
                foreach (var state in json.RootElement.GetProperty("states").EnumerateArray())
                    found.Add(state.GetProperty("name").GetString());
            }
        }

        _states[rsi] = found;
        return found;
    }

    private void CheckMap(IResourceManager resources, string owner, string slot, DisplacementData data)
    {
        Assert.That(data.SizeMaps.ContainsKey(32), $"{owner} {slot}: no map for 32 pixel clothes");
        foreach (var (size, layer) in data.SizeMaps)
        {
            Assert.That(layer.RsiPath, Is.Not.Null, $"{owner} {slot} {size}: no sprite");
            Assert.That(States(resources, layer.RsiPath), Does.Contain(layer.State),
                $"{owner} {slot} {size}: {layer.RsiPath} has no state {layer.State}");
        }
    }

    [Test]
    public async Task EveryCFDisplacementMapExists()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var factory = Server.ResolveDependency<IComponentFactory>();

            Assert.Multiple(() =>
            {
                foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (!prototype.TryComp<InventoryComponent>(out var inventory, factory))
                        continue;

                    foreach (var set in new[] { inventory.Displacements, inventory.FemaleDisplacements, inventory.MaleDisplacements })
                    {
                        foreach (var (slot, data) in set)
                        {
                            if (data.SizeMaps.Values.Any(l => l.RsiPath != null && l.RsiPath.StartsWith("_CF/")))
                                CheckMap(resources, prototype.ID, slot, data);
                        }
                    }
                }

                foreach (var data in SProtoMan.EnumeratePrototypes<DisplacementDataPrototype>())
                {
                    if (data.ID.StartsWith("CF"))
                        CheckMap(resources, data.ID, "organ", data.Displacement);
                }
            });
        });
    }

    /// <summary>
    /// The shader samples the texture atlas with no clamp: a visible map pixel whose source is outside its frame draws
    /// whatever lies beside the clothes in the atlas, which showed as bits of furnaces round a body.
    /// </summary>
    [Test]
    public async Task NoMapSamplesOutsideItsFrame()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var root = SpriteSpecifierSerializer.TextureRoot / "_CF/Mobs/Displacement";
            var sheets = resources.ContentFindFiles(root).Where(p => p.Extension == "png").ToList();
            Assert.That(sheets, Is.Not.Empty);

            // A map holds numbers, not colours: loaded as sRGB, every pixel is moved ~70 pixels across the atlas.
            Assert.Multiple(() =>
            {
                foreach (var meta in resources.ContentFindFiles(root).Where(p => p.Filename == "meta.json"))
                {
                    using var metaStream = resources.ContentFileRead(meta);
                    using var json = JsonDocument.Parse(metaStream);
                    var linear = json.RootElement.TryGetProperty("load", out var load)
                        && load.TryGetProperty("srgb", out var srgb)
                        && srgb.ValueKind == JsonValueKind.False;
                    Assert.That(linear, $"{meta} does not set \"load\": {{ \"srgb\": false }}");
                }
            });

            Assert.Multiple(() =>
            {
                foreach (var path in sheets)
                {
                    var size = path.ToString().Contains("displacement48") ? 48 : 32;
                    using var stream = resources.ContentFileRead(path);
                    using var image = Image.Load<Rgba32>(stream);
                    var bad = 0;
                    for (var y = 0; y < image.Height; y++)
                    {
                        for (var x = 0; x < image.Width; x++)
                        {
                            var pixel = image[x, y];
                            if (pixel.A == 0)
                                continue;

                            var sx = x % size + pixel.R - 128;
                            var sy = y % size + pixel.G - 128;
                            if (sx < 0 || sx >= size || sy < 0 || sy >= size)
                                bad++;
                        }
                    }

                    Assert.That(bad, Is.Zero, $"{path}: {bad} pixels sample outside their frame");
                }
            });
        });
    }

    [Test]
    public async Task OurBodiesBendCP14Clothes()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();

            Assert.Multiple(() =>
            {
                foreach (var id in FittedToCP14)
                {
                    var prototype = SProtoMan.Index<EntityPrototype>(id);
                    Assert.That(prototype.TryComp<InventoryComponent>(out var inventory, factory), $"{id} has no inventory");
                    var displacements = inventory.Displacements;
                    Assert.That(displacements.TryGetValue("shoes", out var shoes), $"{id} does not bend shoes");
                    Assert.That(shoes.SizeMaps[32].RsiPath, Does.StartWith("_CF/Mobs/Displacement/"),
                        $"{id} bends shoes with a map made for stock clothes");

                    // A female map set replaces the whole set, so it must be ours too.
                    foreach (var (slot, data) in inventory.FemaleDisplacements)
                    {
                        Assert.That(data.SizeMaps[32].RsiPath, Does.StartWith("_CF/Mobs/Displacement/"),
                            $"{id} bends {slot} on a female body with a map made for stock clothes");
                    }
                }
            });
        });
    }

    [Test]
    public async Task EyesSitInTheHead()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();

            Assert.Multiple(() =>
            {
                foreach (var id in MovedEyes)
                {
                    var prototype = SProtoMan.Index<EntityPrototype>(id);
                    Assert.That(prototype.TryComp<InitialBodyComponent>(out var body, factory), $"{id} has no body");
                    var organ = SProtoMan.Index<EntityPrototype>(body.Organs[Eyes].Id);
                    Assert.That(organ.TryComp<VisualOrganComponent>(out var visual, factory), $"{id}: eyes are not drawn");
                    Assert.That(visual.Displacement, Is.Not.Null, $"{id}: eyes are drawn on the stock eye row");
                    Assert.That(SProtoMan.HasIndex(visual.Displacement.Value), $"{id}: {visual.Displacement} does not exist");
                }
            });
        });
    }

    [Test]
    public async Task AHarpyHasWings()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var factory = Server.ResolveDependency<IComponentFactory>();

            var group = SProtoMan.Index(HarpyGroup);
            Assert.That(group.Limits.TryGetValue(HumanoidVisualLayers.Wings, out var wings), "No wings in the harpy group");
            Assert.That(wings.Required);
            Assert.That(wings.Default, Is.Not.Empty);

            foreach (var marking in wings.Default)
            {
                var proto = SProtoMan.Index(marking);
                Assert.That(proto.BodyPart, Is.EqualTo(HumanoidVisualLayers.Wings));
            }

            // The right arm takes the wings, which is where the body tab lists them.
            var arm = SProtoMan.Index(HarpyArm);
            Assert.That(arm.TryComp<VisualOrganMarkingsComponent>(out var markings, factory));
            Assert.That(markings.MarkingData.Group.Id, Is.EqualTo("CFHarpy"));
            Assert.That(markings.MarkingData.Layers, Does.Contain(HumanoidVisualLayers.Wings));
            Assert.That(markings.MarkingData.Layers, Does.Contain(HumanoidVisualLayers.RArm));

            var checkedSprites = 0;
            Assert.Multiple(() =>
            {
                foreach (var proto in SProtoMan.EnumeratePrototypes<MarkingPrototype>())
                {
                    if (!proto.ID.StartsWith("CFHarpy"))
                        continue;

                    foreach (var sprite in proto.Sprites.Select(l => l.Sprite))
                    {
                        var rsi = sprite.RsiPath.IsRooted
                            ? sprite.RsiPath.RelativeTo(SpriteSpecifierSerializer.TextureRoot).ToString()
                            : sprite.RsiPath.ToString();
                        Assert.That(States(resources, rsi), Does.Contain(sprite.RsiState),
                            $"{proto.ID}: {sprite.RsiPath} has no state {sprite.RsiState}");
                        checkedSprites++;
                    }
                }
            });
            Assert.That(checkedSprites, Is.GreaterThan(20), "The harpy markings' sprites were not found to check");
        });
    }

    /// <summary>An organ draws itself through its appearance data. Without the component the body part is invisible.</summary>
    [Test]
    public async Task EveryVisualOrganHasAnAppearance()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var organs = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && (p.TryComp<VisualOrganComponent>(out _, factory) || p.TryComp<VisualOrganMarkingsComponent>(out _, factory)))
                .ToList();
            Assert.That(organs.Count(p => p.ID.StartsWith("OrganCF")), Is.GreaterThan(100));
            Assert.That(organs.Where(p => !p.TryComp<AppearanceComponent>(out _, factory)).Select(p => p.ID), Is.Empty);
        });
    }
}
