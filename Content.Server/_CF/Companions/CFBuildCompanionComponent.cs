using Content.Shared.CF.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Companions;

/// <summary>
/// A companion that is a character, not a stat block: at map init it becomes <see cref="Hero"/>'s build, applied as a
/// player's is, and follows the player character nearest it within <see cref="BindTiles"/>. It then levels with its
/// master by the same level up a player takes (<see cref="CFCompanionSystem.MatchOwnerLevel"/>).
/// </summary>
[RegisterComponent]
public sealed partial class CFBuildCompanionComponent : Component
{
    /// <summary>A <c>premadeHero</c>, usually one with <c>listed: false</c>.</summary>
    [DataField(required: true)]
    public ProtoId<CFPremadeHeroPrototype> Hero;

    [DataField]
    public float BindTiles = 2f;
}
