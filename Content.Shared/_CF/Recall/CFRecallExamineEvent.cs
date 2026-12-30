using Robust.Shared.Serialization;

namespace Content.Shared.CF.Recall;

/// <summary>Adds what a character recalls about a creature to the examine popup it has open for it.</summary>
[Serializable, NetSerializable]
public sealed class CFRecallExamineEvent(NetEntity target, int id, bool remembered, CFRecallReport report) : EntityEventArgs
{
    public NetEntity Target = target;

    /// <summary>The examine request it answers, or 0 when the server opened the popup itself.</summary>
    public int Id = id;

    public bool Remembered = remembered;
    public CFRecallReport Report = report;
}
