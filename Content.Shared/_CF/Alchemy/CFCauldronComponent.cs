namespace Content.Shared.CF.Alchemy;

/// <summary>
/// A cauldron, the steady way to brew. On a fire it boils down the herbs, monster parts and bottled brews in its
/// storage, one a second, into its liquid. Once nothing is left to boil down and the liquid is hot enough, everything
/// in it that can react does, with none of the waste and mishaps of mixing elsewhere (<see cref="CFBrewSystem"/>).
/// Its solution has <c>canReact: false</c>, so nothing happens before that. After CP14's cauldron.
/// </summary>
[RegisterComponent]
public sealed partial class CFCauldronComponent : Component
{
    [DataField]
    public string ContainerId = "storagebase";

    [DataField]
    public string SolutionId = "cauldron";

    /// <summary>Kelvin. Every brew's own minimum has to be at or under this.</summary>
    [DataField]
    public float BrewTemperature = 340f;

    [DataField]
    public TimeSpan LastHeatingTime = TimeSpan.Zero;

    /// <summary>How long after its last heat it stops bubbling.</summary>
    [DataField]
    public TimeSpan BubblesFor = TimeSpan.FromSeconds(2);

    [DataField]
    public bool Bubbling;

    /// <summary>What did not fit was already complained about, until there is room again.</summary>
    [DataField]
    public bool Full;
}
