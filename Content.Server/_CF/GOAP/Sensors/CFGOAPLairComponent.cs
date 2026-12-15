namespace Content.Server.CF.GOAP.Sensors;

/// <summary>
/// A creature that keeps a lair, such as a dragon. Its lair is its home. It waits there for what comes in, only goes for
/// an enemy that comes close, and goes back once it strays too far or has been away too long.
/// <see cref="CFGOAPLairSensorSystem"/> reads this.
/// </summary>
[RegisterComponent]
public sealed partial class CFGOAPLairComponent : Component
{
    /// <summary>It goes for an enemy within this many tiles of itself, and waits for anything further away.</summary>
    [DataField]
    public float EngageTiles = 3f;

    /// <summary>Further than this from home, in tiles, it goes back.</summary>
    [DataField]
    public float LeashTiles = 8f;

    /// <summary>Away from home for this long, it goes back, however close it still is.</summary>
    [DataField]
    public TimeSpan ChaseTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Further than this from home, in tiles, it drops even a creature its master sent it at. 0 means an order has no
    /// leash: it keeps after that creature while it lives.
    /// </summary>
    [DataField]
    public float OrderLeashTiles;

    /// <summary>
    /// A target that has kept getting further away, out of reach, for this long is given up. Zero means never, so a lair
    /// keeper such as the dragon chases a runner across its whole lair.
    /// </summary>
    [DataField]
    public TimeSpan GiveUpSeconds = TimeSpan.Zero;

    /// <summary>After giving a creature up, it leaves that creature alone this long unless it comes within reach.</summary>
    [DataField]
    public TimeSpan IgnoreGivenUpFor = TimeSpan.FromSeconds(15);

    /// <summary>The target the three fields below were measured on. Another target starts them again.</summary>
    [ViewVariables]
    public EntityUid? TrackedTarget;

    /// <summary>Where its target stood at the last think, on the map.</summary>
    [ViewVariables]
    public System.Numerics.Vector2? LastTargetPosition;

    /// <summary>When its target began running from it.</summary>
    [ViewVariables]
    public TimeSpan? OutpacedSince;

    /// <summary>When its target was last seen moving away from it.</summary>
    [ViewVariables]
    public TimeSpan LastFledAt;

    /// <summary>The creature it last gave up on.</summary>
    [ViewVariables]
    public EntityUid? GaveUpOn;

    /// <summary>Until when it leaves <see cref="GaveUpOn"/> alone.</summary>
    [ViewVariables]
    public TimeSpan GaveUpUntil;

    /// <summary>When it last left home.</summary>
    [ViewVariables]
    public TimeSpan? AwaySince;

    /// <summary>It has set off back, and keeps going until it is home.</summary>
    [ViewVariables]
    public bool Returning;
}
