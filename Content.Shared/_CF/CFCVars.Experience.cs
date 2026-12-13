using Robust.Shared.Configuration;

namespace Content.Shared.CF;

public sealed partial class CFCVars
{
    /// <summary>
    /// How far, in tiles, a party member may be from a kill, a hazard or a finished quest and still share its XP and
    /// count toward the party's size. Farther members, members on another map and dead ones get nothing.
    /// </summary>
    public static readonly CVarDef<float> XpShareRange =
        CVarDef.Create("cf.xp_share_range", 60f, CVar.SERVERONLY);

    /// <summary>The party size the XP tables are written for: the Player Core's four.</summary>
    public static readonly CVarDef<int> XpPartyBaseline =
        CVarDef.Create("cf.xp_party_baseline", 4, CVar.SERVERONLY);

    /// <summary>
    /// How XP shrinks above the baseline: <c>pf2e</c> (baseline / size each, the Player Core's rule), <c>flat</c>
    /// (<see cref="XpPartyFlatPercent"/> off per extra character) or <c>none</c>.
    /// </summary>
    public static readonly CVarDef<string> XpPartyScaling =
        CVarDef.Create("cf.xp_party_scaling", "pf2e", CVar.SERVERONLY);

    /// <summary>For <c>flat</c> scaling: the percent taken off each character's XP per character above the baseline.</summary>
    public static readonly CVarDef<float> XpPartyFlatPercent =
        CVarDef.Create("cf.xp_party_flat_percent", 20f, CVar.SERVERONLY);

    /// <summary>The least share of an award, in percent, a character gets however big the party.</summary>
    public static readonly CVarDef<float> XpPartyMinPercent =
        CVarDef.Create("cf.xp_party_min_percent", 10f, CVar.SERVERONLY);
}
