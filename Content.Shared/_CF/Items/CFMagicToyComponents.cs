using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Items;

/// <summary>Used in hand, it becomes something bigger on the tile in front of the user, for good (a Marvelous Miniature).</summary>
[RegisterComponent]
public sealed partial class CFUnfoldsComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Into;

    [DataField]
    public SoundSpecifier? Sound;
}

/// <summary>
/// The Immovable Rod. Used in hand, it hangs in the air on the tile in front of the user, and nothing gets past or moves
/// it until someone picks it up, which presses the button again.
/// </summary>
[RegisterComponent]
public sealed partial class CFImmovableRodComponent : Component
{
    [ViewVariables]
    public bool Locked;
}

/// <summary>
/// The Predictable Silver Piece: used in hand it is tossed, and lands on the side its owner rubbed, which is chosen with
/// a verb nobody else hears about.
/// </summary>
[RegisterComponent]
public sealed partial class CFTrickCoinComponent : Component
{
    [DataField]
    public CFCoinSide Side;

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("CFCoins");
}

public enum CFCoinSide : byte
{
    /// <summary>Left to chance.</summary>
    Fair,
    Heads,
    Tails,
}

/// <summary>
/// The Bag of Weasels: now and then a hand that reaches into it comes out with a weasel. What was reached for stays
/// inside the bag.
/// </summary>
[RegisterComponent]
public sealed partial class CFWeaselBagComponent : Component
{
    [DataField]
    public float Chance = 0.5f;

    [DataField(required: true)]
    public EntProtoId Weasel;

    /// <summary>Taken out this tick: looked at in the next, when it is known where they went.</summary>
    [ViewVariables]
    public List<EntityUid> Taken = new();
}

/// <summary>The Gloves of Carelessness, on the gloves: their wearer is <see cref="CFCarelessComponent"/>.</summary>
[RegisterComponent]
public sealed partial class CFCarelessGlovesComponent : Component
{
}

/// <summary>Whatever this creature takes in hand may fly out of it again.</summary>
[RegisterComponent]
public sealed partial class CFCarelessComponent : Component
{
    public const int FlatDc = 11;

    /// <summary>15 feet.</summary>
    public const float FlingTiles = 3f;

    [ViewVariables]
    public List<EntityUid> Taken = new();
}

/// <summary>A bag that is gone once the last thing is taken out of it, as a Necklace of Fireballs is with its last bead.</summary>
[RegisterComponent]
public sealed partial class CFSpentWhenEmptyComponent : Component
{
}

/// <summary>A conjured thing that lasts as long as someone holds it, and <see cref="Seconds"/> more (a Necklace of Knives).</summary>
[RegisterComponent]
public sealed partial class CFFadesUnheldComponent : Component
{
    [DataField]
    public float Seconds = 6;
}
