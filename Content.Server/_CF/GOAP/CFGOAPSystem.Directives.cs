using Content.Shared.CF.Algorithms;
using Content.Shared.CF.Actions;
using Content.Shared.CF.GOAP;
using Content.Shared.CF.Character;
using Content.Shared.CF.Factions;
using Content.Shared.Mobs.Components;

namespace Content.Server.CF.GOAP;

/// <summary>Directives: the tactical phase a brain is in, read from its blackboard before it picks a goal.</summary>
public sealed partial class CFGOAPSystem
{
    /// <summary>How far round itself, in tiles, a creature counts enemies and allies for its blackboard.</summary>
    private const float BlackboardTiles = 6f;

    /// <summary>
    /// The directive that holds now, which it records along with the tactics it brings. Null, and nothing recorded,
    /// for a creature without directives.
    /// </summary>
    private CFGOAPDirective? ResolveDirective(Entity<CFGOAPComponent> ent)
    {
        NoteFight(ent);
        if (ent.Comp.Directives is not { } id || !_prototypes.TryIndex(id, out var directives))
        {
            ent.Comp.Directive = null;
            ent.Comp.DirectiveTactics = null;
            return null;
        }

        var directive = CFGOAPDirectiveTree.Resolve(directives.Root, Blackboard(ent));
        ent.Comp.Directive = directive?.Id;
        ent.Comp.DirectiveTactics = directive?.Tactics;
        return directive;
    }

    /// <summary>A combat goal only while the directive lists it, or lists nothing. Every other goal always.</summary>
    private static bool DirectiveAllows(CFGOAPDirective directive, CFGOAPGoalPrototype goal)
    {
        return !goal.Combat || directive.Goals == null || directive.Goals.Contains(goal.ID);
    }

    private void NoteFight(Entity<CFGOAPComponent> ent)
    {
        if (ent.Comp.Target == null)
            ent.Comp.FightSince = null;
        else
            ent.Comp.FightSince ??= _timing.CurTime;
    }

    /// <summary>What it knows this think, for its directives. Counts what is within 6 tiles.</summary>
    public CFGOAPBlackboard Blackboard(Entity<CFGOAPComponent> ent)
    {
        var board = new CFGOAPBlackboard
        {
            Facts = ent.Comp.Facts,
            Health = Health(ent),
            LowestAllyHealth = 1f,
            SinceFightStart = ent.Comp.FightSince is { } since ? _timing.CurTime - since : TimeSpan.Zero,
        };

        if (TryComp(ent, out CFActionPoolComponent? pool))
        {
            board.ActionsLeft = (int) MathF.Floor(MathF.Max(0f, pool.Stamina) / MathF.Max(0.01f, pool.StaminaPerAction));
            board.MapStage = Math.Min(pool.MapAttacks, 2);
        }

        using var near = _creatures.Rent();
        _space.GetEntitiesInRadius(_transform.GetMapCoordinates(ent), BlackboardTiles + CFSpatialQuerySystem.BodyRadius, near.List);
        foreach (var other in near.List)
        {
            if (other.Owner == ent.Owner || _mobState.IsDead(other.Owner, other.Comp))
                continue;

            if (_factions.CanHarm(ent, other.Owner))
            {
                if (_mobState.IsIncapacitated(other.Owner, other.Comp))
                    continue;

                board.EnemiesNear++;
                board.CasterSeen |= HasComp<CFSpellbookComponent>(other.Owner);
                continue;
            }

            // A stranger it only cannot harm (a player with PvP off, a shopkeeper) is no ally of its own.
            if (_factions.GetAlliance(ent, other.Owner) != CFAlliance.Party)
                continue;

            board.AlliesNear++;
            if (_mobState.IsCritical(other.Owner, other.Comp))
                board.DyingAllies++;

            var health = Health(other.Owner);
            if (health >= board.LowestAllyHealth)
                continue;

            board.LowestAllyHealth = health;
            board.LowestAlly = other.Owner;
        }

        board.Outnumbered = board.EnemiesNear / (float) (board.AlliesNear + 1);
        return board;
    }
}
