using Content.Shared.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Languages;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Items;

/// <summary>Raised on a <see cref="CFWornMagicComponent"/> item as it begins to work for someone.</summary>
[ByRefEvent]
public readonly record struct CFWornMagicBeganEvent(EntityUid Wearer);

/// <summary>Raised on a <see cref="CFWornMagicComponent"/> item as it stops working for someone who is still there.</summary>
[ByRefEvent]
public readonly record struct CFWornMagicEndedEvent(EntityUid Wearer);

#region Marks on the wearer, given through CFWornMagic's "wearer" list

/// <summary>It sees in dim light as well as in bright light (Eyes of the Cat, Moonlit Chain).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFLentLowLightComponent : Component;

/// <summary>The curse of a Cloak of Immolation: fire damage sets its wearer alight.</summary>
[RegisterComponent]
public sealed partial class CFVolatileClothComponent : Component;

/// <summary>It has an elixir collar on, which empties itself into its neck as a fight begins.</summary>
[RegisterComponent]
public sealed partial class CFCollaredComponent : Component;

/// <summary>A delaying aeon stone circles its head: the first time dying would kill it, it does not.</summary>
[RegisterComponent]
public sealed partial class CFDeathDelayedComponent : Component;

/// <summary>Resistance to persistent damage of any type. What cannot get through it ends (preserving aeon stone).</summary>
[RegisterComponent]
public sealed partial class CFPersistentWardComponent : Component
{
    [DataField]
    public int Amount = 3;
}

/// <summary>Its spell attack rolls go against this defense and not Armor Class (Shadow Signet).</summary>
[RegisterComponent]
public sealed partial class CFShadowSignetWearerComponent : Component
{
    [DataField]
    public CFDefenseType Against = CFDefenseType.ArmorClass;
}

#endregion

/// <summary>Languages a worn item speaks for its wearer (Choker of Elocution). Which ones is chosen with a verb.</summary>
[RegisterComponent]
public sealed partial class CFWornLanguagesComponent : Component
{
    [DataField]
    public int Count = 1;

    /// <summary>The languages on it, the oldest first. Filled with common ones at random as it is made.</summary>
    [DataField]
    public List<ProtoId<CFLanguagePrototype>> Languages = new();

    /// <summary>Those its wearer did not know, to be forgotten again.</summary>
    [ViewVariables]
    public List<ProtoId<CFLanguagePrototype>> Given = new();
}

/// <summary>A belt tied to a small space of its own. What is in it weighs nothing.</summary>
[RegisterComponent]
public sealed partial class CFRetrievalBeltComponent : Component
{
    public const string Container = "cf-retrieval";

    [DataField]
    public int Limit = 1;

    /// <summary>What comes out next. The last thing put in when it is not set.</summary>
    [ViewVariables]
    public EntityUid? Next;
}

/// <summary>On a retrieval belt's actions.</summary>
[RegisterComponent]
public sealed partial class CFRetrievalActionComponent : Component
{
    /// <summary>Puts the held item in. Otherwise takes one out.</summary>
    [DataField]
    public bool Store;
}

public sealed partial class CFRetrievalActionEvent : InstantActionEvent;

/// <summary>A collar that takes an elixir and injects it as its wearer's fight begins.</summary>
[RegisterComponent]
public sealed partial class CFElixirCollarComponent : Component
{
    public const string Slot = "elixir";
}

/// <summary>An aeon stone that keeps its wearer from dying once, and is then <see cref="Into"/>.</summary>
[RegisterComponent]
public sealed partial class CFDelayingStoneComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Into;
}

/// <summary>A miniature that is a chest once. Closed, the chest is a key with everything in it.</summary>
[RegisterComponent]
public sealed partial class CFKeyChestComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Key;

    /// <summary>The most Bulk it closes over.</summary>
    [DataField]
    public int MaxBulk = 10;
}

/// <summary>The key of a <see cref="CFKeyChestComponent"/>: used in hand it is a chest again, for good.</summary>
[RegisterComponent]
public sealed partial class CFChestKeyComponent : Component
{
    public const string Container = "cf-chest";

    [DataField(required: true)]
    public EntProtoId Chest;
}

/// <summary>A thrown bead that comes back to whoever threw it some time after it burst (Eternal Eruption).</summary>
[RegisterComponent]
public sealed partial class CFReformsComponent : Component
{
    public const string Container = "cf-reforming";

    /// <summary>2d4 hours in the rules, at 5 minutes an hour.</summary>
    [DataField]
    public float Seconds = 1500;

    [ViewVariables]
    public EntityUid? Thrower;

    [ViewVariables]
    public TimeSpan At;
}

/// <summary>On a held action aimed at a spot: raises something to climb there (Rope of Climbing).</summary>
[RegisterComponent]
public sealed partial class CFRaiseLadderActionComponent : Component
{
    /// <summary>One stretch of it, for each level climbed.</summary>
    [DataField(required: true)]
    public EntProtoId Ladder;

    /// <summary>How many levels it reaches. A level is 10 feet.</summary>
    [DataField]
    public int Levels = 5;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
}

public sealed partial class CFRaiseLadderEvent : WorldTargetActionEvent;

/// <summary>Used in hand it is a ladder up or down from the tile in front, for good (Marvelous Miniature).</summary>
[RegisterComponent]
public sealed partial class CFUnfoldsLadderComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Ladder;

    [DataField]
    public int Levels = 1;
}

/// <summary>A ladder set up away from a wall, with the unseen edge a climber leans on. The edge goes with it.</summary>
[RegisterComponent]
public sealed partial class CFFreeLadderComponent : Component
{
    [DataField]
    public EntProtoId Edge = "CFLadderEdge";

    [ViewVariables]
    public EntityUid? EdgeEntity;
}

/// <summary>What a rope has raised, so that it lets go of the old place for a new one.</summary>
[RegisterComponent]
public sealed partial class CFClimbingRopeComponent : Component
{
    [ViewVariables]
    public List<EntityUid> Raised = new();
}

/// <summary>On the Insistent Door Knocker's action: the wall aimed at is a door until the knocker is taken off.</summary>
[RegisterComponent]
public sealed partial class CFKnockDoorActionComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Door;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg");
}

public sealed partial class CFKnockDoorEvent : WorldTargetActionEvent;

/// <summary>A door that was a wall. The knocker is on it.</summary>
[RegisterComponent]
public sealed partial class CFKnockedDoorComponent : Component
{
    public const string Container = "cf-knocker";

    [DataField]
    public EntProtoId? Wall;

    [DataField]
    public Angle WallRotation;
}

/// <summary>A weapon with better runes in dim light and darkness (Gloom Blade).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFGloomBladeComponent : Component
{
    [DataField]
    public int Potency = 2;

    [DataField]
    public int Striking = 1;
}
