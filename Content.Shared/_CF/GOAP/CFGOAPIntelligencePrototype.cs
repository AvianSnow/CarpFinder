using Robust.Shared.Prototypes;

namespace Content.Shared.CF.GOAP;

/// <summary>
/// What a creature's wits let it do, by its Intelligence modifier. The tier with the highest <see cref="CFGOAPWitTier.AtLeast"/>
/// that the modifier reaches is used. A creature with no intelligence set fights as every brain did before it.
/// </summary>
[Prototype("goapIntelligence")]
public sealed partial class CFGOAPIntelligencePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<CFGOAPWitTier> Tiers = new();

    /// <summary>The tier for an Intelligence modifier, or null when none reaches it.</summary>
    public CFGOAPWitTier? For(int intelligence)
    {
        CFGOAPWitTier? best = null;
        foreach (var tier in Tiers)
        {
            if (intelligence >= tier.AtLeast && (best == null || tier.AtLeast > best.AtLeast))
                best = tier;
        }

        return best;
    }
}

[DataDefinition]
public sealed partial class CFGOAPWitTier
{
    /// <summary>The lowest Intelligence modifier this tier is for.</summary>
    [DataField(required: true)]
    public int AtLeast;

    /// <summary>Walks through fire and other temporary dangers. Lava, chasms and the void it still fears.</summary>
    [DataField]
    public bool IgnoresHazards;

    /// <summary>How far each target's score may wander either way, as a share of it: 0.3 is up to 30% off.</summary>
    [DataField]
    public float Noise;

    /// <summary>Whether it singles out spellcasters. Without this, a caster is just another foe to it.</summary>
    [DataField]
    public bool WeighsCasters;

    /// <summary>
    /// Its Wisdom decides whether it reads a target's armor, in place of its tactics' insight: +3 or more reads it,
    /// below that it takes every fight to be even.
    /// </summary>
    [DataField]
    public bool InsightFromWisdom = true;
}
