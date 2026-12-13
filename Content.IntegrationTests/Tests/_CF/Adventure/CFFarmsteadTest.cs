using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// Goblin Cellars' site: one ruined farmhouse over a cellar, with its roof on the level above. The shaper is pure, but
/// the site and its room kinds are prototypes, so this runs in a game.
/// </summary>
[TestFixture]
[TestOf(typeof(CFHouseShaper))]
public sealed class CFFarmsteadTest : GameTest
{
    private static readonly ProtoId<CFAdventureSitePrototype> Farmstead = "Farmstead";

    private readonly Dictionary<string, bool> _hard = new();

    /// <summary>Whether a prototype has a hard fixture and is no door, so nobody walks through it.</summary>
    private bool Hard(EntProtoId id)
    {
        if (_hard.TryGetValue(id.Id, out var hard))
            return hard;

        // A door opens, so it is no wall.
        var factory = Server.ResolveDependency<Robust.Shared.GameObjects.IComponentFactory>();
        var proto = SProtoMan.Index(id);
        hard = !proto.TryComp<Content.Shared.Doors.Components.DoorComponent>(out _, factory) &&
               proto.TryComp<Robust.Shared.Physics.FixturesComponent>(out var fixtures, factory) &&
               fixtures.Fixtures.Values.Any(f => f.Hard);
        _hard[id.Id] = hard;
        return hard;
    }

    [Test]
    public async Task FarmsteadIsOneRuinedHouseOverACellarUnderARoof()
    {
        await Server.WaitAssertion(() =>
        {
            var site = SProtoMan.Index(Farmstead);
            Assert.That(site.Generator, Is.InstanceOf<CFHousesGenerator>());
            var gen = (CFHousesGenerator) site.Generator;
            var kinds = SProtoMan.EnumeratePrototypes<CFSiteRoomPrototype>().ToDictionary(k => k.ID, k => k);
            var prefabs = new Dictionary<string, IReadOnlyList<Vector2i>>();

            Assert.Multiple(() =>
            {
                for (var seed = 0; seed < 20; seed++)
                {
                    var shape = new CFSiteShape();
                    CFHouseShaper.Shape(gen, kinds, prefabs, seed, Vector2i.Zero, shape, raise: true);

                    // One building: every room on the ground lies inside one footprint the size of a farmhouse.
                    Assert.That(shape.Rooms, Is.Not.Empty, $"Seed {seed}: the farmhouse has rooms.");
                    if (shape.Rooms.Count == 0)
                        continue;

                    var left = shape.Rooms.Min(r => r.Bounds.Left);
                    var right = shape.Rooms.Max(r => r.Bounds.Right);
                    var bottom = shape.Rooms.Min(r => r.Bounds.Bottom);
                    var top = shape.Rooms.Max(r => r.Bounds.Top);
                    Assert.That(right - left, Is.LessThanOrEqualTo(14), $"Seed {seed}: one building, not a village.");
                    Assert.That(top - bottom, Is.LessThanOrEqualTo(14), $"Seed {seed}: one building, not a village.");

                    Assert.That(shape.Levels.TryGetValue(-1, out var cellar) && cellar.Floor.Count > 0,
                        $"Seed {seed}: a cellar below.");
                    Assert.That(shape.Levels.TryGetValue(1, out var roof) && roof.Tiles.Count > 0,
                        $"Seed {seed}: the roof on the level above.");
                    Assert.That(shape.Stairs.Any(s => s.Depth == -1) || shape.Ladders.Any(l => l.Depth == -1),
                        $"Seed {seed}: a stair or ladder up out of the cellar.");

                    // Walk from the yard. Open as the village's own test counts it, and the opening over the cellar
                    // stair, which is walked down through. A tile is blocked only where something with a hard fixture
                    // stands: Occupied also holds carpets and cobwebs some room kinds call solid, which only keeps
                    // crates off them.
                    var free = new HashSet<Vector2i>(shape.Walkable);
                    free.UnionWith(shape.Crossable);
                    free.ExceptWith(shape.Entities.Where(e => Hard(e.Id)).Select(e => e.Tile));
                    free.UnionWith(shape.Holes);
                    var start = free.Where(t => t.X < left - 1 || t.Y < bottom - 1).OrderBy(t => t.X + t.Y).First();
                    var seen = new HashSet<Vector2i> { start };
                    var queue = new Queue<Vector2i>();
                    queue.Enqueue(start);
                    while (queue.TryDequeue(out var tile))
                    {
                        foreach (var step in new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) })
                        {
                            var next = tile + step;
                            if (free.Contains(next) && seen.Add(next))
                                queue.Enqueue(next);
                        }
                    }

                    // The way down to the cellar can be walked to from outside: where the cellar's stair arrives on
                    // the ground, or the tile a ladder is stepped off onto.
                    var up = shape.Stairs.Where(st => st.Depth == -1).Select(st => st.Tile + st.Climb)
                        .Concat(shape.Ladders.Where(l => l.Depth == -1).Select(l => l.StepOff))
                        .ToList();
                    Assert.That(up.Any(seen.Contains), $"Seed {seed}: the way down to the cellar can be walked to from outside.");
                }
            });
        });
    }
}
