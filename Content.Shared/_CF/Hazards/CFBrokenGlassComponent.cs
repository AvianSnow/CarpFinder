using Robust.Shared.Audio;

namespace Content.Shared.CF.Hazards;

/// <summary>
/// Broken glass, such as a smashed window's frame. A creature whose body has touched it for
/// <see cref="TouchTime"/> rolls Reflex against <see cref="Dc"/>, and again every <see cref="TouchTime"/> while it
/// stays: a failure knocks it prone, and a critical failure also cuts it for <see cref="CriticalDamage"/>.
/// Only the creature's own hard body counts, never its flanking sensor, so merely being near the frame is not touching it.
/// </summary>
[RegisterComponent]
public sealed partial class CFBrokenGlassComponent : Component
{
    [DataField]
    public TimeSpan TouchTime = TimeSpan.FromSeconds(2);

    [DataField]
    public int Dc = 15;

    [DataField]
    public int CriticalDamage = 1;

    [DataField]
    public string DamageType = "Slashing";

    [DataField]
    public SoundSpecifier? FallSound = new SoundCollectionSpecifier("GlassCrack");

    /// <summary>How many of each creature's fixtures touch this one. Server only.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, int> Contacts = new();

    /// <summary>When each touching creature rolls next. Server only.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> NextRoll = new();
}
