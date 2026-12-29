using Content.Shared.CF.Character;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Items;

/// <summary>
/// An item that casts spells while it is held: a wand, a staff or a deck of cards. This says which spells. What a cast
/// costs is on the component beside it: <see cref="CFWandComponent"/>, <see cref="CFStaffComponent"/> or
/// <see cref="CFSpellCardsComponent"/>. <see cref="CFSpellItemSystem"/> decides who may cast, and the server gives the actions.
/// </summary>
[RegisterComponent]
public sealed partial class CFSpellItemComponent : Component
{
    [DataField(required: true)]
    public List<CFSpellItemSpell> Spells = new();

    /// <summary>Actions beside the spells, such as a Wand of Legerdemain's spotlight.</summary>
    [DataField]
    public List<EntProtoId> Actions = new();

    /// <summary>The spell actions and then the others, in order.</summary>
    [ViewVariables]
    public List<EntityUid?> ActionEntities = new();

    /// <summary>When a spell was last cast from it.</summary>
    [ViewVariables]
    public TimeSpan CastAt = TimeSpan.MinValue;
}

[DataDefinition]
public sealed partial class CFSpellItemSpell
{
    /// <summary>The spell's action, an entity with <c>CFSpell</c>.</summary>
    [DataField(required: true)]
    public EntProtoId Action;

    /// <summary>The rank it is cast at. 0 for a cantrip.</summary>
    [DataField]
    public int Rank;
}

/// <summary>On a spell action that an item lends. The item pays for the cast, never the caster's slots.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFItemSpellComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Item;

    /// <summary>The rank it is cast at, which comes from the item and never from a client.</summary>
    [DataField, AutoNetworkedField]
    public int Rank;
}

/// <summary>
/// A wand: its spell once a day. Overcharging casts it once more, and then a DC 10 flat check says whether the wand is
/// only broken or burnt out for good.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFWandComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Used;

    /// <summary>The holder chose to overcharge it: the next cast is the risky one.</summary>
    [DataField, AutoNetworkedField]
    public bool Armed;

    [DataField, AutoNetworkedField]
    public bool Overcharged;

    /// <summary>It casts nothing until someone repairs it.</summary>
    [DataField, AutoNetworkedField]
    public bool Broken;

    /// <summary>When it was last made ready by a long rest, so that a party cannot pass it round the beds.</summary>
    [ViewVariables]
    public TimeSpan? RestedAt;
}

/// <summary>
/// A staff: charges for its spells, which a spellcaster puts in as they prepare it. A spell costs its rank, a cantrip nothing.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFStaffComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Charges;

    [DataField, AutoNetworkedField]
    public int MaxCharges;

    /// <summary>Only whoever prepared it can cast from it.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Preparer;

    [ViewVariables]
    public TimeSpan? PreparedAt;
}

/// <summary>A deck of cards with one cantrip on each. Anyone can use them. A card is gone once it is cast.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSpellCardsComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Cards = 5;

    [DataField, AutoNetworkedField]
    public int MaxCards = 5;
}

/// <summary>On a caster that has prepared a staff since its last long rest. It can prepare no other until the next.</summary>
[RegisterComponent]
public sealed partial class CFStaffBondComponent : Component
{
    [DataField]
    public EntityUid Staff;

    /// <summary>A prepared caster has given up a slot for more charges, which works once a day.</summary>
    [DataField]
    public bool GaveSlot;
}

/// <summary>A wand that burnt out or a deck with no cards left. It does nothing, is worth nothing, and is soon gone.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFSpentSpellItemComponent : Component
{
    /// <summary>The spell it cast last may still be going, and needs its action, which is kept in the item.</summary>
    [ViewVariables]
    public TimeSpan GoneAt;
}

/// <summary>Raised on an item's spell action once its cast is paid for.</summary>
[ByRefEvent]
public readonly record struct CFItemSpellCastEvent(EntityUid Caster, EntityUid Item);

[Serializable, NetSerializable]
public sealed partial class CFMendWandDoAfterEvent : SimpleDoAfterEvent;
