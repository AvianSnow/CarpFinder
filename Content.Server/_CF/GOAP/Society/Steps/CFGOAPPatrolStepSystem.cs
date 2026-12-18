using System.Numerics;
using Content.Server.CF.GOAP.Steps;
using Content.Shared.CF.GOAP;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.GOAP.Society.Steps;

/// <summary>
/// A tribe's guard, with nothing to fight, walks the nest's edge: to the next of eight spots on a ring round the fire,
/// where it stands a few seconds looking out, and then on to the one after. It is the guard's way of idling.
/// </summary>
public sealed partial class CFGOAPPatrolStepSystem : CFGOAPStepSystem
{
    /// <summary>How many spots the ring has.</summary>
    public const int Points = 8;

    /// <summary>Within this of a spot, in tiles, it has got there.</summary>
    private const float Arrival = 1f;

    /// <summary>A walk that takes longer than this is given up, and it rests where it is.</summary>
    private static readonly TimeSpan GiveUp = TimeSpan.FromSeconds(20);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFGOAPTribeSystem _tribes = default!;

    protected override CFGOAPStep Kind => CFGOAPStep.Patrol;

    /// <summary>The <paramref name="index"/>-th of <see cref="Points"/> spots evenly round the nest, the first due east.</summary>
    public static Vector2 Point(Vector2 nest, float radius, int index)
    {
        var angle = MathF.Tau * (index % Points) / Points;
        return nest + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
    }

    public override void Begin(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (!TryComp(ent, out CFGOAPSocialComponent? social))
            return;

        social.PatrolRestUntil = null;
        social.PatrolPoint = null;
        if (!_tribes.TryGetTribe(ent, out var tribe) || tribe.Comp.Nest is not { } nestCoords)
            return;

        var nest = _transform.ToMapCoordinates(nestCoords);
        if (nest.MapId != _transform.GetMapId(ent.Owner))
            return;

        // A walled or cramped nest may have no floor on the full ring: a smaller ring is tried, and at last the fire.
        var full = tribe.Comp.NestTiles * tribe.Comp.PatrolShare;
        foreach (var share in Rings)
        {
            for (var step = 1; step <= Points; step++)
            {
                var index = (social.PatrolIndex + step) % Points;
                var point = Point(nest.Position, full * share, index);
                if (!Steering.IsWalkable(ent, new MapCoordinates(point, nest.MapId)))
                    continue;

                social.PatrolIndex = index;
                social.PatrolPoint = point;
                Steering.Travel(ent, point, alone: true);
                return;
            }
        }

        social.PatrolPoint = nest.Position;
        Steering.Travel(ent, nest.Position, alone: true);
    }

    /// <summary>The rings tried, as shares of the full one.</summary>
    private static readonly float[] Rings = { 1f, 0.6f, 0.3f };

    public override bool Run(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        if (!TryComp(ent, out CFGOAPSocialComponent? social))
            return true;

        var now = _timing.CurTime;

        // No nest to walk round (gone, or on another level): it stands its watch where it is, rather than plan again each think.
        if (social.PatrolPoint is not { } point)
        {
            social.PatrolRestUntil ??= now + TimeSpan.FromSeconds(_random.NextFloat(3f, 6f));
            return now >= social.PatrolRestUntil;
        }

        if (social.PatrolRestUntil is { } rest)
            return now >= rest;

        var here = _transform.GetMapCoordinates(ent).Position;
        if (Vector2.Distance(here, point) > Arrival && now < ent.Comp.StepTime + GiveUp)
        {
            Steering.Travel(ent, point, alone: true);
            return false;
        }

        Steering.Stop(ent.Owner);
        social.PatrolRestUntil = now + TimeSpan.FromSeconds(_random.NextFloat(3f, 6f));
        return false;
    }

    public override void End(Entity<CFGOAPComponent> ent, CFGOAPActionPrototype action)
    {
        Steering.Stop(ent.Owner);
        if (!TryComp(ent, out CFGOAPSocialComponent? social))
            return;

        social.PatrolRestUntil = null;
        social.PatrolPoint = null;
    }
}
