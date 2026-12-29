using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Paper;

/// <summary>A handwriting a paper can be written in: <c>[hand="Quill"]</c>.</summary>
[Prototype("paperHand")]
public sealed partial class CFPaperHandPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ResPath Font;

    /// <summary>The size that reads well. These fonts differ a lot in how large they draw.</summary>
    [DataField]
    public int Size = 20;
}

/// <summary>
/// What a paper looks like when its text begins with <c>[page="Diary"/]</c>: the sheet, its colour, the ink and the
/// hand it is written in. The tag may name another <c>hand</c> or <c>ink</c>.
/// </summary>
[Prototype("paperLook")]
public sealed partial class CFPaperLookPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ResPath Background;

    [DataField]
    public Color Tint = Color.White;

    /// <summary>The edge of the background that is not stretched: left, top, right, bottom.</summary>
    [DataField]
    public Vector4 Edge = new(16, 16, 16, 16);

    [DataField]
    public bool Tile;

    [DataField]
    public float Scale = 1f;

    /// <summary>Room between the sheet's edge and the writing.</summary>
    [DataField]
    public Vector4 Margin = new(28, 24, 24, 24);

    /// <summary>A picture over the writing, such as a divider.</summary>
    [DataField]
    public ResPath? Header;

    /// <summary>A picture under the writing, such as a seal.</summary>
    [DataField]
    public ResPath? Footer;

    [DataField]
    public Color Ink = Color.FromHex("#4a3b2c");

    [DataField(required: true)]
    public ProtoId<CFPaperHandPrototype> Hand;

    /// <summary>How tall it opens, for a page with more on it than stock's 660 shows.</summary>
    [DataField]
    public float? Height;

    /// <summary>Stains, mud and seals on the sheet, under the writing.</summary>
    [DataField]
    public List<CFPaperMark> Marks = new();
}

/// <summary>Something on a sheet that is not writing, at its place on the sheet.</summary>
[DataDefinition]
public sealed partial class CFPaperMark
{
    [DataField(required: true)]
    public ResPath Texture;

    [DataField]
    public Color Tint = Color.White;

    /// <summary>Where its middle is: 0, 0 is the sheet's top left corner and 1, 1 its bottom right.</summary>
    [DataField]
    public Vector2 At = new(0.5f, 0.5f);

    [DataField]
    public int Scale = 4;
}

/// <summary>A drawing in the middle of a line of its own: <c>[picture="WardingCircle"/]</c>.</summary>
[Prototype("paperPicture")]
public sealed partial class CFPaperPicturePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ResPath Texture;

    [DataField]
    public Color Tint = Color.White;

    [DataField]
    public int Scale = 4;
}
