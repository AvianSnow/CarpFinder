using Content.Shared.CF.Checks;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Recall;

[Serializable, NetSerializable]
public enum CFRecallDefenseKind : byte
{
    Weakness,
    Resistance,
    Immunity,
}

[Serializable, NetSerializable]
public sealed class CFRecallDefense
{
    public CFRecallDefenseKind Kind;

    /// <summary>Already localized, such as "fire" or "all damage except force".</summary>
    public string Label = string.Empty;

    /// <summary>The cfDamageType it is about, when it is about one. It colours the chip.</summary>
    public string? DamageType;

    /// <summary>Zero for an immunity.</summary>
    public int Amount;
}

/// <summary>One account of a creature. A critical failure's is false and looks no different.</summary>
[Serializable, NetSerializable]
public sealed class CFRecallFacts
{
    public int Level;
    public bool ExactLevel;
    public int? ArmorClass;
    public CFDefenseType WeakestSave;
    public List<CFRecallDefense> Defenses = new();
}

/// <summary>What a character got from Recall Knowledge about one creature.</summary>
[Serializable, NetSerializable]
public sealed class CFRecallReport
{
    public bool Failed;

    /// <summary>Dubious Knowledge: two accounts, one of them wrong.</summary>
    public bool Dubious;

    /// <summary>None after a failure, two when dubious.</summary>
    public List<CFRecallFacts> Facts = new();
}
