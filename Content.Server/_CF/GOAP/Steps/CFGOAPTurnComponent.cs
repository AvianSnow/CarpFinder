using Content.Server.CF.GOAP.Tactics;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>The burst a creature is spending, from <see cref="CFGOAPTurnStepSystem"/>. Empty between bursts.</summary>
[RegisterComponent]
public sealed partial class CFGOAPTurnComponent : Component
{
    /// <summary>The parts of this burst, in order.</summary>
    [ViewVariables]
    public List<CFGOAPTurnPart> Parts = new();

    /// <summary>The part it is on.</summary>
    [ViewVariables]
    public int Index;

    [ViewVariables]
    public bool PartStarted;

    /// <summary>When the part it is on began, to give up on a Strike that never lands.</summary>
    [ViewVariables]
    public TimeSpan PartSince;

    /// <summary>The Strike it is on has been paid for.</summary>
    [ViewVariables]
    public bool Paid;
}
