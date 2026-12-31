using Robust.Shared.Serialization;

namespace Content.Shared.CF.RollLog;

/// <summary>One line for a player's chat log: a roll, damage, healing or a fall, already worded for that player.</summary>
[Serializable, NetSerializable]
public sealed class CFRollLogEvent : EntityEventArgs
{
    /// <summary>The line with its colours, as chat markup. Names in it are escaped.</summary>
    public readonly string Markup;

    public CFRollLogEvent(string markup)
    {
        Markup = markup;
    }
}
