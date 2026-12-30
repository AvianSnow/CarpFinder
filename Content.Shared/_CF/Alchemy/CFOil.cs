using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Alchemy;

/// <summary>What an oil is put on.</summary>
public enum CFOilUse : byte
{
    /// <summary>A creature's skin: <see cref="CFOilComponent.Effects"/> run on it.</summary>
    Creature,
    Weapon,
    WeaponOrArmor,

    /// <summary>Any loose item, up to <see cref="CFOilComponent.MaxBulk"/>.</summary>
    Item,

    /// <summary>A shield that has lost Hit Points, or a broken wand or toolkit.</summary>
    Damaged,
    Lock,

    /// <summary>Something long and thin that can pass for a snake.</summary>
    Snakelike,
}

/// <summary>
/// A bottle of oil: 1 action to put on something, and it is used up. Click what it goes on, or use it in hand for the
/// weapon in the other hand, the armor worn, or yourself. What stays on an item is <see cref="CFOiledComponent"/>.
/// <c>CFOilSystem</c> on the server.
/// </summary>
[RegisterComponent]
public sealed partial class CFOilComponent : Component
{
    [DataField(required: true)]
    public CFOilUse Use;

    [DataField]
    public float MaxBulk = 1f;

    /// <summary>What it leaves on the item, and for how long.</summary>
    [DataField]
    public CFOilCoat? Coat;

    [DataField]
    public float Seconds = 60f;

    /// <summary>The kinds it can be, picked by right-click before it is used. The first until then.</summary>
    [DataField]
    public List<CFOilKind> Kinds = new();

    [DataField]
    public int Kind;

    /// <summary>Run on the creature it is put on, or on whoever puts it on a weapon.</summary>
    [DataField]
    public List<CFEffect> Effects = new();

    /// <summary>Only a creature that void heals (oil of unlife).</summary>
    [DataField]
    public bool VoidHealed;

    /// <summary>Hit Points given back to a shield.</summary>
    [DataField]
    public int Mends;

    /// <summary>Added to checks to pick the lock.</summary>
    [DataField]
    public int LockBonus;

    /// <summary>What the item turns into for <see cref="Seconds"/>.</summary>
    [DataField]
    public EntProtoId? Snake;
}

/// <summary>One kind of an oil that comes in several: a rune, or a weapon group.</summary>
[DataDefinition]
public sealed partial class CFOilKind
{
    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public ProtoId<CFPropertyRunePrototype>? Rune;

    [DataField]
    public CFWeaponGroup? Group;
}

/// <summary>What an oil does for the item it is on.</summary>
[DataDefinition]
public sealed partial class CFOilCoat
{
    /// <summary>As the fundamental runes of the same name. The better of the two counts.</summary>
    [DataField]
    public int Potency;

    [DataField]
    public int Striking;

    [DataField]
    public int Resilient;

    /// <summary>A property rune beside the item's own. It takes no slot.</summary>
    [DataField]
    public ProtoId<CFPropertyRunePrototype>? Rune;

    [DataField]
    public bool Weightless;

    /// <summary>The first wound it deals glows (oil of revelation).</summary>
    [DataField]
    public bool Reveals;

    /// <summary>Whoever takes the item in hand, other than who oiled it, comes away with red hands.</summary>
    [DataField]
    public bool Stains;
}

/// <summary>An item with oil on it. It holds one oil at a time: the last one put on.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CFOiledComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Potency;

    [DataField, AutoNetworkedField]
    public int Striking;

    [DataField, AutoNetworkedField]
    public int Resilient;

    [DataField, AutoNetworkedField]
    public ProtoId<CFPropertyRunePrototype>? Rune;

    /// <summary>The weapon counts as one of this group (weapon-weird oil).</summary>
    [DataField, AutoNetworkedField]
    public CFWeaponGroup? Group;

    [DataField, AutoNetworkedField]
    public bool Weightless;

    /// <summary>The bottle it came from, for whoever examines it.</summary>
    [DataField, AutoNetworkedField]
    public string Oil = string.Empty;

    [ViewVariables]
    public bool Reveals;

    [ViewVariables]
    public bool Stains;

    [ViewVariables]
    public EntityUid? By;

    [ViewVariables, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Oil in a lock. Server only.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFOiledLockComponent : Component
{
    [DataField]
    public int Bonus;

    /// <summary>The first critical failure has been let off already.</summary>
    [DataField]
    public bool Forgave;

    [DataField, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Red hands from touching what was not theirs (oil of ownership).</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFStainedHandsComponent : Component
{
    [DataField, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>A snake that was a thing, which it is again as it goes. The thing is inside it.</summary>
[RegisterComponent]
public sealed partial class CFFalseSnakeComponent : Component
{
    public const string Container = "cf-false-snake";
}
