using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Templates;

/// <summary>What the GM's template window shows: the creature, every template and whether it is on or could be.</summary>
[Serializable, NetSerializable]
public sealed class CFTemplateEuiState(
    NetEntity creature,
    string name,
    int level,
    List<CFTemplateRow> rows,
    string summary) : EuiStateBase
{
    public readonly NetEntity Creature = creature;
    public readonly string Name = name;
    public readonly int Level = level;
    public readonly List<CFTemplateRow> Rows = rows;

    /// <summary>AC, Hit Points and saves as they are now, so a GM sees what a tick did.</summary>
    public readonly string Summary = summary;
}

/// <summary>One template in the window. <see cref="Refusal"/> says why it cannot go on, when it cannot.</summary>
[Serializable, NetSerializable]
public sealed record CFTemplateRow(string Id, string Name, string Description, bool On, string? Refusal);

/// <summary>Put a template on the creature, or take it off.</summary>
[Serializable, NetSerializable]
public sealed class CFTemplateSetMessage(string id, bool on) : EuiMessageBase
{
    public readonly string Id = id;
    public readonly bool On = on;
}
