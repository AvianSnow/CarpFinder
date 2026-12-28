using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// A potion, elixir, poison or bomb that is a bottle of one brewed reagent. An empty vial that takes
/// <see cref="CFBrewSystem.Dose"/> units of the reagent becomes this item, and a cauldron pours it back out.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFBottledBrewComponent : Component
{
    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;
}

/// <summary>An empty vial. Used on a puddle or an open vessel with a dose of a brew in it, it becomes that potion.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFEmptyVialComponent : Component
{
    [DataField]
    public SoundSpecifier FillSound = new SoundPathSpecifier("/Audio/Effects/Fluids/watersplash.ogg", AudioParams.Default.WithVolume(-6f));
}

/// <summary>What one of this item refines into, at a mortar or in a hot cauldron: a herb, or a monster's parts.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFRefinableComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> Yields = new();
}

/// <summary>
/// Brews that came together outside a cauldron this tick, on their solution. The next tick spoils a share of them and
/// rolls once for a mishap, however many reactions ran.
/// </summary>
[RegisterComponent]
public sealed partial class CFUnstableBrewComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> Made = new();

    /// <summary>Who poured the last of it in. Unknown when it was spilled.</summary>
    [DataField]
    public EntityUid? Mixer;
}

/// <summary>Reaction effect on every brew: steady in a cauldron, wasteful and risky anywhere else.</summary>
public sealed partial class CFBrewed : EntityEffectBase<CFBrewed>
{
    /// <summary>The reaction this is on, for how much it made.</summary>
    [DataField(required: true)]
    public ProtoId<ReactionPrototype> Reaction;
}
