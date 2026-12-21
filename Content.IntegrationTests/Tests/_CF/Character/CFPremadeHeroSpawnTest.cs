using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// A premade hero spawns with everything it was built with: each item it bought is carried (in a hand, worn, or in the
/// bag), not left on the floor, and each spell it picked is an action it has, prepared if its class prepares.
/// </summary>
[TestFixture]
[TestOf(typeof(CFCharacterSpawnSystem))]
public sealed class CFPremadeHeroSpawnTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static IEnumerable<string> Heroes() => CFPremadeHeroTest.Iconics;

    [Test]
    [TestCaseSource(nameof(Heroes))]
    public async Task AHeroSpawnsWithItsGearAndSpells(string id)
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        var problems = new List<string>();

        await Server.WaitPost(() =>
        {
            var prototypes = Server.ProtoMan;
            var hero = prototypes.Index<CFPremadeHeroPrototype>(id);
            var profile = CFPremadeHeroes.CreateProfile(prototypes, Server.ResolveDependency<MarkingManager>(), hero);
            profile.EnsureValid(ServerSession!, IoCManager.Instance!);

            var mob = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.Local(0, 0), hero.Job, profile, null);
            var spawned = new PlayerSpawnCompleteEvent(mob, ServerSession!, hero.Job, false, true, 0, EntityUid.Invalid, profile);
            SEntMan.EventBus.RaiseLocalEvent(mob, spawned, true);

            // Each item a loadout gives, counted by prototype, must be carried somewhere on the body.
            var wanted = new Dictionary<string, int>();
            foreach (var gearId in hero.Gear)
            {
                var gear = prototypes.Index(gearId);
                foreach (var item in gear.Inhand.Concat(gear.Equipment.Values).Concat(gear.Storage.Values.SelectMany(list => list)))
                {
                    wanted[item.Id] = wanted.GetValueOrDefault(item.Id) + 1;
                }
            }

            var carried = new Dictionary<string, int>();
            var loose = new List<string>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out _))
            {
                if (meta.EntityPrototype?.ID is not { } proto || !wanted.ContainsKey(proto))
                    continue;

                if (CarriedBy(uid, mob))
                    carried[proto] = carried.GetValueOrDefault(proto) + 1;
                else
                    loose.Add(proto);
            }

            foreach (var (item, count) in wanted)
            {
                if (carried.GetValueOrDefault(item) < count)
                    problems.Add($"{item}: {carried.GetValueOrDefault(item)} of {count} carried");
            }

            foreach (var item in loose)
                problems.Add($"{item} left on the floor");

            // Each spell picked is an action the hero has.
            var spells = SEntMan.System<SharedActionsSystem>().GetActions(mob)
                .Select(action => SEntMan.TryGetComponent(action, out CFSpellComponent spell) ? spell.Spell.Id : null)
                .Where(spell => spell != null)
                .ToHashSet();

            foreach (var pick in hero.Build.Spells)
            {
                if (!spells.Contains(pick.Spell.Id))
                    problems.Add($"no action for {pick.Spell}");
            }

            // A prepared caster has its rank 1 picks prepared, so it can cast them before its first long rest.
            var cls = prototypes.Index(hero.Build.Class!.Value);
            if (cls.Spellcasting is { Prepared: true })
            {
                var entry = CFCastingEntries.Main(SEntMan.GetComponentOrNull<CFSpellbookComponent>(mob));
                foreach (var pick in hero.Build.Spells.Where(pick => pick.Rank > 0))
                {
                    if (entry == null || entry.PreparedSlots.All(slot => slot.Spell != pick.Spell))
                        problems.Add($"{pick.Spell} is not prepared");
                }
            }

            // Nobody sets out encumbered: the sheets these follow are all under their limit.
            var encumbrance = SEntMan.System<CFEncumbranceSystem>();
            var bulk = encumbrance.CarriedTenths(mob);
            var strength = encumbrance.Strength(mob);
            if (CFBulk.IsEncumbered(bulk, strength))
                problems.Add($"starts encumbered: {CFBulk.Format(bulk)} Bulk carried, and the limit is {CFBulk.EncumberedBase + strength}");
        });

        Assert.That(problems, Is.Empty, $"{id} did not spawn with what it was built with.");
    }

    /// <summary>Whether the item sits on the mob: in a hand, a worn slot, or something worn, however deep.</summary>
    private bool CarriedBy(EntityUid item, EntityUid mob)
    {
        var parent = SEntMan.GetComponent<TransformComponent>(item).ParentUid;
        for (var depth = 0; depth < 8 && parent.IsValid(); depth++)
        {
            if (parent == mob)
                return true;

            parent = SEntMan.GetComponent<TransformComponent>(parent).ParentUid;
        }

        return false;
    }
}
