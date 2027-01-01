using Robust.Shared.GameStates;

namespace Content.Shared.CF.Spells;

/// <summary>
/// A creature's Focus Points: what focus spells, some reactions and some Strikes cost. One pool for the whole creature,
/// whatever gave the points, so a Monk with no spell slots has one and a caster with two kinds of spells has one.
/// Spent and regained through <see cref="CFFocusSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFFocusPoolComponent : Component
{
    /// <summary>The size of the pool, at most <see cref="CFFocusSystem.MaxFocusPoints"/>.</summary>
    [DataField, AutoNetworkedField]
    public int FocusPoints;

    [DataField, AutoNetworkedField]
    public int FocusSpent;

    /// <summary>
    /// The one point in the pool is there only so its owner can call a lost companion. The first point from anything
    /// else takes its place (<c>CFCharacterFeatureSystem.LendFocusPoint</c>).
    /// </summary>
    [DataField]
    public bool Lent;
}
