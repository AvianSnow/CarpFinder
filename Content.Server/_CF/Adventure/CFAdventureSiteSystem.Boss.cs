using System.Linq;
using Content.Server.CF.GOAP.Encounters;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Adventure.Generation;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Templates;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CF.Adventure;

public sealed partial class CFAdventureSiteSystem
{
    /// <summary>
    /// A paced mega dungeon's core: its lair's boss and an escort, spending the extreme budget for the party
    /// (<see cref="CFEncounterPacing.Ceiling"/>). Whenever both fit, it is a toss which: the boss as it is with a larger
    /// escort, or the boss elite with a smaller one. A party of level 2 or lower never meets a boss above + 2: it comes
    /// weak instead. The escort is creatures of the site's own pools up to + 2, set round the boss.
    /// </summary>
    private List<EntityUid> FillBossFight(CFAdventureSitePrototype site, Entity<MapGridComponent> grid, Vector2i bossTile,
        int partyLevel, int partySize)
    {
        var coordinates = _maps.GridTileToLocal(grid, grid.Comp, bossTile);
        CFGOAPEncounterSpawnerComponent? spawner = null;
        foreach (var found in _lookup.GetEntitiesInRange<CFGOAPEncounterSpawnerComponent>(coordinates, 0.75f))
        {
            spawner = found.Comp;
            break;
        }

        var budget = CFEncounterPacing.Ceiling(CFDungeonKind.Mega, partySize);
        if (spawner == null)
        {
            Log.Warning($"Site {site.ID}: no boss spawner at its boss's place, so its core fight is only an escort.");
            return SpawnEscort(site, coordinates, budget, partyLevel, partySize);
        }

        var levels = BossLevels(spawner);
        // Monster Core's steps: an elite of level 0 or lower goes up 2, a weak level 1 down 2.
        int Step(CFAdjustmentKind kind, int level)
        {
            return kind switch
            {
                CFAdjustmentKind.Elite => CFTemplateRules.LevelStep(CFTemplateAdjustment.Elite, level),
                CFAdjustmentKind.Weak => CFTemplateRules.LevelStep(CFTemplateAdjustment.Weak, level),
                _ => 0,
            };
        }

        int Cost(CFAdjustmentKind kind)
        {
            return levels.Sum(level => CFEncounterRules.Cost(level + Step(kind, level), partyLevel, false));
        }

        bool Fits(CFAdjustmentKind kind)
        {
            var max = CFEncounterRules.MaxRelative(CFThreat.Extreme, partyLevel);
            return levels.All(level => level + Step(kind, level) - partyLevel <= max) && Cost(kind) <= budget;
        }

        var choices = new List<CFAdjustmentKind>();
        if (Fits(CFAdjustmentKind.None))
            choices.Add(CFAdjustmentKind.None);
        if (Fits(CFAdjustmentKind.Elite))
            choices.Add(CFAdjustmentKind.Elite);

        CFAdjustmentKind adjustment;
        if (choices.Count > 0)
        {
            adjustment = _random.Pick(choices);
        }
        else
        {
            // Too strong for the party even as it is: weak, which is as low as the rules go.
            adjustment = CFAdjustmentKind.Weak;
            if (!Fits(CFAdjustmentKind.Weak))
                Log.Warning($"Site {site.ID}: its boss is too strong for a party of {partySize} at level {partyLevel} even weak.");
        }

        spawner.Adjustment = adjustment;
        return SpawnEscort(site, coordinates, budget - Cost(adjustment), partyLevel, partySize);
    }

    /// <summary>The levels of what a spawner will bring: the mobs typed into it, or its encounter's, to its count.</summary>
    private List<int> BossLevels(CFGOAPEncounterSpawnerComponent spawner)
    {
        var ids = new List<string>();
        var count = spawner.Amount;
        if (!string.IsNullOrWhiteSpace(spawner.Mobs))
        {
            ids.AddRange(spawner.Mobs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        else if (_prototypes.TryIndex<CFGOAPEncounterPrototype>(spawner.Encounter, out var encounter))
        {
            ids.AddRange(encounter.Mobs.Select(m => m.Id));
            if (count <= 0)
                count = encounter.Count;
        }

        if (ids.Count == 0)
            return new List<int>();

        if (count <= 0)
            count = ids.Count;

        var levels = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            if (_prototypes.TryIndex<EntityPrototype>(ids[i % ids.Count], out var proto)
                && proto.TryComp(out CFCombatantComponent? combat, Factory))
            {
                levels.Add(combat.Level);
            }
        }

        return levels;
    }

    /// <summary>The boss's escort: what is left of the core's budget, spent on the site's creatures up to + 2.</summary>
    private List<EntityUid> SpawnEscort(CFAdventureSitePrototype site, Robust.Shared.Map.EntityCoordinates coordinates,
        int budget, int partyLevel, int partySize)
    {
        var escort = new List<EntityUid>();
        if (budget <= 0)
            return escort;

        foreach (var creature in PlanEncounter(CreaturesFor(site), CFThreat.Moderate, budget, partyLevel, partySize))
        {
            escort.Add(SpawnPlanned(creature, coordinates));
        }

        return escort;
    }
}
