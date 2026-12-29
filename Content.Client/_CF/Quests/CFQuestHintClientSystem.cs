using System.Numerics;
using Content.Shared.CF.Quests;
using Robust.Shared.Map;

namespace Content.Client.CF.Quests;

/// <summary>
/// Draws the footprints and glint the server sends to this player: entities of
/// this client's own, which despawn by themselves.
/// </summary>
public sealed partial class CFQuestHintClientSystem : EntitySystem
{
    /// <summary>How far each foot is set to its side, and ahead of or behind the middle, in tiles.</summary>
    private const float Side = 0.15f;
    private const float Stride = 0.2f;

    [SubscribeNetworkEvent]
    private void OnFootprints(CFQuestFootprintsEvent args)
    {
        var heading = Vector2.UnitY;
        for (var i = 0; i < args.Points.Count; i++)
        {
            var at = GetCoordinates(args.Points[i]);
            if (!at.IsValid(EntityManager))
                continue;

            // Toward the next print. The last one, and the one before stairs, keep the heading.
            if (i + 1 < args.Points.Count)
            {
                var next = GetCoordinates(args.Points[i + 1]);
                var step = next.Position - at.Position;
                if (next.EntityId == at.EntityId && step != Vector2.Zero)
                    heading = Vector2.Normalize(step);
            }

            var left = new Vector2(-heading.Y, heading.X) * Side;
            var turn = new Angle(Math.Atan2(heading.Y, heading.X) - Math.PI / 2);
            Print("CFQuestFootprintLeft", at.Offset(left - heading * Stride), turn);
            Print("CFQuestFootprintRight", at.Offset(heading * Stride - left), turn);
        }
    }

    private void Print(string prototype, EntityCoordinates at, Angle turn)
    {
        SpawnAttachedTo(prototype, at, rotation: turn);
    }

    [SubscribeNetworkEvent]
    private void OnGlint(CFQuestGlintEvent args)
    {
        var at = GetCoordinates(args.At);
        if (at.IsValid(EntityManager))
            SpawnAttachedTo("CFQuestGlint", at);
    }
}
