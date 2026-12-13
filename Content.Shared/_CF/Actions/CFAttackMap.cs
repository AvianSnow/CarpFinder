namespace Content.Shared.CF.Actions;

/// <summary>How a check with the attack trait that is not a Strike (Shove, Trip, Grapple, Disarm) uses the multiple attack penalty.</summary>
public enum CFAttackMap : byte
{
    /// <summary>No penalty, and it does not count: a reaction, or a maneuver an ally makes for the user (a Commander's tactic).</summary>
    None,

    /// <summary>Takes the current penalty and counts as an attack, as any maneuver used as an action does.</summary>
    Count,

    /// <summary>Takes the penalty of the Strike just made, then counts (Slam Down: both count, but the penalty rises only after both).</summary>
    WithStrike,

    /// <summary>Takes the penalty of the Strike just made and does not count (a monster's Grab, Knockdown or Push).</summary>
    AfterStrike,
}
