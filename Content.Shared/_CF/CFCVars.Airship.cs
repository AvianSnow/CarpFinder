using Robust.Shared.Configuration;

namespace Content.Shared.CF;

public sealed partial class CFCVars
{
    /// <summary>
    /// A sinking airship is drawn shrinking below its own size, with what lies under it painted over its real floor.
    /// It costs a full-screen copy each frame such a climb is in view, so a slow machine can turn it off and keep the
    /// cheaper look (shrinking from large back to its size).
    /// </summary>
    public static readonly CVarDef<bool> AirshipShrinkInPlace =
        CVarDef.Create("cf.airship_shrink_in_place", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
