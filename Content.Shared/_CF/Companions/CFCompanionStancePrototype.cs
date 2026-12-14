using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Companions;

/// <summary>
/// How far a companion chases, set by its master from its right-click menu. Each stance only sets numbers on the
/// companion's lair leash (<c>CFGOAPLairComponent</c>), so a new one is data.
/// </summary>
[Prototype("companionStance")]
public sealed partial class CFCompanionStancePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The verb's text.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Where the verb comes in the menu.</summary>
    [DataField]
    public int Order;

    /// <summary>Further than this from its master, in tiles, it comes back.</summary>
    [DataField]
    public float LeashTiles = 10f;

    /// <summary>Further than this from its master, in tiles, it drops even a creature it was sent at.</summary>
    [DataField]
    public float OrderLeashTiles = 20f;

    /// <summary>Away from its master this long, it comes back.</summary>
    [DataField]
    public TimeSpan ChaseTime = TimeSpan.FromSeconds(20);

    /// <summary>A target that keeps running this long is let go.</summary>
    [DataField]
    public TimeSpan GiveUpSeconds = TimeSpan.FromSeconds(6);

    /// <summary>
    /// When above 0, it only picks enemies within this many tiles of its master or itself. A creature it was sent at
    /// is still fought.
    /// </summary>
    [DataField]
    public float GuardTiles;
}
