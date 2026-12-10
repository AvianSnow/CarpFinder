using Robust.Shared.GameStates;

namespace Content.Shared.CF.Actions;

/// <summary>
/// Puts an action on the radial wheel. Spell rank 0 is a cantrip.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFRadialSlotComponent : Component
{
    [DataField, AutoNetworkedField]
    public CFRadialGroup Group = CFRadialGroup.Action;

    /// <summary>
    /// Used when <see cref="Group"/> is <see cref="CFRadialGroup.Spell"/>. 0 is a cantrip.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int SpellRank;

    /// <summary>
    /// Actions this activity spends. 0 uses the default: 1 for an action, the spell's catalog cost for a spell.
    /// Free activities and reactions stay at 0 and spend nothing.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Actions;

    /// <summary>Where this goes in the HUD deck, unless it is a spell. Spells sort by their rank.</summary>
    [DataField, AutoNetworkedField]
    public CFDeckSection Tab = CFDeckSection.ClassFeatures;

    /// <summary>False keeps it off the radial wheel, for actions that already have a stock input.</summary>
    [DataField, AutoNetworkedField]
    public bool Wheel = true;

    /// <summary>
    /// The cost icon the HUD draws over this action. Auto works it out from the cost. Set it for an action that pays in
    /// its own system and so sits in the Free group (the basic actions), or None for one with no cost in actions.
    /// </summary>
    [DataField, AutoNetworkedField]
    public CFCostIcon CostIcon = CFCostIcon.Auto;
}

/// <summary>What an action costs, as the HUD shows it on the action's button.</summary>
public enum CFCostIcon : byte
{
    Auto,
    None,
    One,
    Two,
    Three,
    Free,
    Reaction,

    /// <summary>One to three actions, picked as it is used.</summary>
    Variable,
}

public enum CFDeckSection : byte
{
    Common,
    ClassFeatures,

    /// <summary>Goes with the focus spells, for Refocus.</summary>
    Focus,
}

public enum CFRadialGroup : byte
{
    /// <summary>An activity that costs one, two, or three actions.</summary>
    Action,

    /// <summary>Not shown. Reactions resolve in code when their trigger happens.</summary>
    Reaction,

    Free,

    Spell,
}
