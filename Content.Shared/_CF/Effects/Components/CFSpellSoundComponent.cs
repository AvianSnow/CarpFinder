using Robust.Shared.Audio;

namespace Content.Shared.CF.Effects;

/// <summary>
/// On a spell or other source: the sounds it makes, in place of the ones <see cref="CFVfxSystem"/> would pick
/// from its damage type or traits. Only for show.
/// </summary>
[RegisterComponent]
public sealed partial class CFSpellSoundComponent : Component
{
    /// <summary>Heard from the caster as it is cast. Left out, the damage type or the traits decide.</summary>
    [DataField]
    public SoundSpecifier? Cast;

    /// <summary>
    /// Heard where it lands: on the creature it is aimed at, when a bolt arrives, or where an area starts.
    /// Left out, nothing is heard there.
    /// </summary>
    [DataField]
    public SoundSpecifier? Impact;

    /// <summary>No sound as it is cast, whatever its damage type or traits.</summary>
    [DataField]
    public bool Silent;
}
