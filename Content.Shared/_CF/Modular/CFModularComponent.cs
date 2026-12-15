using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Modular;

/// <summary>
/// An armor or weapon whose look the player chooses piece by piece, at the bench named by <see cref="Bench"/>.
/// The pieces are only for show: no number changes. After CP14's <c>CP14ModularCraftStartPointComponent</c>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CFModularComponent : Component
{
    /// <summary>Which pieces fit: a part fits when its <c>group</c> is this.</summary>
    [DataField(required: true)]
    public string Group = string.Empty;

    [DataField]
    public List<ProtoId<CFModularSlotPrototype>> Slots = new();

    /// <summary>The piece in each filled slot.</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<CFModularSlotPrototype>, ProtoId<CFModularPartPrototype>> Installed = new();

    /// <summary>The <c>recipeTags</c> tag a workbench needs to dress this item.</summary>
    [DataField(required: true)]
    public ProtoId<TagPrototype> Bench;

    /// <summary>Pieces put on at map init, for loot, NPCs and mapping.</summary>
    [DataField]
    public List<ProtoId<CFModularPartPrototype>> Preset = new();

    /// <summary>Client-side: the sprite layer keys the pieces added to the icon.</summary>
    [ViewVariables]
    public List<string> RevealedLayers = new();
}

/// <summary>Raised on a modular item after its pieces change.</summary>
[ByRefEvent]
public readonly record struct CFModularChangedEvent;
