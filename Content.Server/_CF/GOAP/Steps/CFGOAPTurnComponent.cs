using Content.Server.CF.GOAP.Tactics;

namespace Content.Server.CF.GOAP.Steps;

/// <summary>The burst a creature is spending, from <see cref="CFGOAPTurnStepSystem"/>. Empty between bursts.</summary>
[RegisterComponent]
public sealed partial class CFGOAPTurnComponent : Component
{
    /// <summary>The parts of this burst, in order.</summary>
    [ViewVariables]
    public List<CFGOAPTurnOption> Parts = new();

    /// <summary>A burst of an aid turn has been spent, so the step is over.</summary>
    [ViewVariables]
    public bool Done;

    /// <summary>
    /// A part of this burst is done, so the rest come back to back. It stays set when the rest is planned again.
    /// </summary>
    [ViewVariables]
    public bool Continuing;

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
