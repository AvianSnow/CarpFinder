using System.Numerics;
using Content.Shared.CF.Airship;
using Content.Shared.CF.ZLevels.Core.EntitySystems;

namespace Content.Client.CF.Airship;

/// <summary>Orthographic height is a displacement along screen Y, even when the camera turns.</summary>
public static class CFAirshipClimbProjection
{
    public static Vector2 LevelShift(Angle eyeRotation, float levels)
    {
        return (-eyeRotation).RotateVec(new Vector2(0f, levels * CFSharedZLevelsSystem.ZLevelOffset));
    }

    /// <summary>Keep scenery fully visible through the level overhead, then fade it over the next gap.</summary>
    public static float SceneryOpacity(float depth)
    {
        return Math.Clamp(2f - depth, 0f, 1f);
    }

    /// <summary>
    /// Timed climbs stay on the lower map. Ascents move to the destination at the end,
    /// descents at the start. Pilot flight moves a whole transit map in the viewport,
    /// so the deck, sprites and rider's eye need no additional displacement.
    /// </summary>
    public static float DeckHeight(TimeSpan now, CFAirshipClimbComponent climb)
    {
        if (climb.PilotControlled || climb.Duration <= TimeSpan.Zero)
            return 0f;

        var remaining = Math.Clamp((float) ((climb.EndsAt - now) / climb.Duration), 0f, 1f);
        return climb.Offset > 0 ? climb.Offset * (1f - remaining) : -climb.Offset * remaining;
    }
}
