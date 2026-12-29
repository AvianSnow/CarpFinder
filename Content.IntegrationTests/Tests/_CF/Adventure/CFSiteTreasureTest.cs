#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Adventure;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Items;
using Content.Shared.CF.Shop;
using Content.Server.CF.Temperature;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Adventure;

/// <summary>
/// Nothing a player can open in a generated site is empty, and a shop's showcase always holds a magic item the party
/// could use, worth no more than a severe encounter's treasure.
/// </summary>
[TestFixture]
public sealed class CFSiteTreasureTest : GameTest
{
    private static readonly EntProtoId Showcase = "CFClosetGlassShowcaseShop";
    private static readonly ProtoId<TagPrototype> Magical = "CFMagical";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private List<EntityUid> Inside(EntityUid box)
    {
        var id = SEntMan.HasComponent<EntityStorageComponent>(box) ? "entity_storage" : StorageComponent.ContainerId;
        return SEntMan.System<SharedContainerSystem>().TryGetContainer(box, id, out var inside)
            ? inside.ContainedEntities.ToList()
            : new List<EntityUid>();
    }

    [Test]
    public async Task AShowcaseHoldsAMagicItemForTheParty([Values(1, 2, 3, 5, 7, 10)] int level)
    {
        var map = await CFDevMap.Load(Pair, new Box2i(-1, -1, 2, 2));
        await Server.WaitAssertion(() =>
        {
            var sites = SEntMan.System<CFAdventureSiteSystem>();
            var tags = SEntMan.System<TagSystem>();
            var found = new HashSet<string>();
            for (var i = 0; i < 40; i++)
            {
                var box = SEntMan.SpawnAttachedTo(Showcase, map.Local(0, 0));
                Assert.That(Inside(box), Is.Empty, "One that no site laid is empty.");
                sites.FillFurniture((box, SEntMan.GetComponent<CFTreasureComponent>(box)), level);

                var items = Inside(box);
                var magic = items.Where(item => tags.HasTag(item, Magical) && SEntMan.HasComponent<CFItemComponent>(item)).ToList();
                Assert.That(magic, Is.Not.Empty, $"Level {level}: a showcase with no magic item.");
                Assert.That(items.Max(item => SEntMan.TryGetComponent(item, out CFItemComponent? comp) ? comp.Level : 0),
                    Is.LessThanOrEqualTo(level + 1));
                Assert.That(items.Sum(item => CFCoins.EntityPrice(SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype!)),
                    Is.LessThanOrEqualTo(CFEncounterRules.TreasureCopper(level, CFThreat.Severe)));
                found.UnionWith(items.Select(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype!.ID));
                SEntMan.DeleteEntity(box);
            }

            Assert.That(found.Count, Is.GreaterThan(8), "They are not all alike.");
        });
    }

    /// <summary>The hand-made adventures' showcases, which stood empty, hold something too.</summary>
    [TestCase("DragonDungeon")]
    public async Task AMappedAdventuresShowcasesAreFilled(string id)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CFPlanetSystem>().LoadMade(SProtoMan.Index<CFAdventurePrototype>(id)), Is.Not.Null);
            var count = 0;
            var query = SEntMan.AllEntityQueryEnumerator<CFTreasureComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                count++;
                Assert.That(Inside(uid), Is.Not.Empty);
            }

            Assert.That(count, Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task NothingToOpenInASiteIsEmpty([Values("Houses", "Farmstead", "Dungeon", "Crypt")] string id, [Values(1, 2, 3)] int seed)
    {
        Task<EntityCoordinates?>? building = null;
        await Server.WaitPost(() => building = SEntMan.System<CFAdventureSiteSystem>()
            .Generate(SProtoMan.Index<CFAdventureSitePrototype>(id), 3, 4, seed));
        for (var i = 0; i < 600 && !building!.IsCompleted; i++)
        {
            await Pair.RunTicksSync(5);
        }

        var entrance = await building!;
        Assert.That(entrance, Is.Not.Null);
        await Server.WaitAssertion(() =>
        {
            var map = SEntMan.System<SharedTransformSystem>().GetMapId(entrance!.Value);
            var containers = SEntMan.System<SharedContainerSystem>();
            var empty = new List<string>();
            var boxes = 0;
            var query = SEntMan.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out var xform, out var meta))
            {
                // A bag, a creature and a hearth's fuel are not furniture to look in.
                if (xform.MapID != map
                    || !SEntMan.HasComponent<EntityStorageComponent>(uid) && !SEntMan.HasComponent<StorageComponent>(uid)
                    || SEntMan.HasComponent<ItemComponent>(uid)
                    || SEntMan.HasComponent<MobStateComponent>(uid)
                    || SEntMan.HasComponent<CFFireplaceComponent>(uid)
                    || containers.IsEntityInContainer(uid))
                {
                    continue;
                }

                boxes++;
                if (Inside(uid).Count == 0)
                    empty.Add(meta.EntityPrototype?.ID ?? "?");
            }

            Assert.That(boxes, Is.GreaterThan(3));
            Assert.That(empty, Is.Empty, $"{empty.Count} of {boxes} empty: {string.Join(", ", empty)}");
        });
    }
}
