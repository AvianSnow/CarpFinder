namespace Content.Shared.CF.GOAP;

/// <summary>Something a creature can tell about a possible target, each from 0 to 1.</summary>
public enum CFGOAPInput : byte
{
    /// <summary>The share of Hit Points it is missing.</summary>
    MissingHp,

    /// <summary>How easy it is to hit: 1 at AC 10, 0 at AC 30. A creature without the insight to read armor takes 0.5.</summary>
    LowAc,

    /// <summary>1 beside it, 0 at 12 tiles or more.</summary>
    Proximity,

    /// <summary>1 when it casts spells: it has a spellbook or is sustaining a spell.</summary>
    IsCaster,

    /// <summary>How much cover this creature would have from it: 0 none, 1 greater.</summary>
    Cover,

    /// <summary>How many other enemies stand within 2 tiles of it, a quarter each: what an area would catch.</summary>
    ClusterDensity,

    /// <summary>For a companion: 1 when it is a foe within 2 tiles of the master.</summary>
    ThreatensMaster,
}

/// <summary>One line of a target's score: an input, the curve it goes through, and how much it counts.</summary>
[DataDefinition]
public sealed partial class CFGOAPConsideration
{
    [DataField(required: true)]
    public CFGOAPInput Input;

    [DataField]
    public CFGOAPCurve Curve = new();

    [DataField]
    public float Weight = 1f;
}
