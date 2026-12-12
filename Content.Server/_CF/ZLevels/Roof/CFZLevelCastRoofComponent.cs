namespace Content.Server.CF.ZLevels.Roof;

/// <summary>
/// The tiles of a lower grid that <see cref="CFZLevelsRoofSystem"/> roofed because a level above covers them, by grid
/// tile index. Only these are ever un-roofed by the z-level system, so a roof laid some other way (a generated cave or
/// crypt, a flat house roof) is left alone. Server-only and not networked: the roof itself is on
/// <c>RoofComponent</c>.
/// </summary>
[RegisterComponent]
public sealed partial class CFZLevelCastRoofComponent : Component
{
    public HashSet<Vector2i> Cast = new();
}
