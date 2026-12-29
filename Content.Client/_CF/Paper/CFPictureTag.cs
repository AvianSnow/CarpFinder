using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared.CF.Paper;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Paper;

/// <summary><c>[picture="WardingCircle"/]</c>: a <see cref="CFPaperPicturePrototype"/> in the middle of its line.</summary>
public sealed partial class CFPictureTag : IMarkupTagHandler
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;

    public string Name => "picture";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (node.Value.StringValue is not { } id || !_prototypes.TryIndex<CFPaperPicturePrototype>(id, out var picture))
            return false;

        control = new CFPaperLine(new TextureRect
        {
            Texture = _resources.GetTexture(picture.Texture),
            TextureScale = new Vector2(picture.Scale, picture.Scale),
            ModulateSelfOverride = picture.Tint,
        });
        return true;
    }
}

/// <summary><c>[ribbon="MISSING"/]</c>: a word on a red ribbon across the page.</summary>
public sealed partial class CFRibbonTag : IMarkupTagHandler
{
    private const string Ribbon = "/Textures/_CF/Interface/Pack/Ribbons/red_gilded_swallow.png";
    private const int MaxLength = 40;

    [Dependency] private IResourceCache _resources = default!;

    public string Name => "ribbon";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (node.Value.StringValue is not { Length: > 0 and <= MaxLength } words)
            return false;

        var box = new StyleBoxTexture { Texture = _resources.GetTexture(Ribbon), TextureScale = new Vector2(2, 2) };
        box.SetPatchMargin(StyleBox.Margin.Horizontal, 9);
        box.SetPatchMargin(StyleBox.Margin.Vertical, 6);
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 48);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 8);
        control = new CFPaperLine(new PanelContainer
        {
            PanelOverride = box,
            Children = { new Label { Text = words, StyleClasses = { "LabelHeadingBigger" }, FontColorOverride = Color.White } },
        });
        return true;
    }
}

/// <summary>Keeps what it holds in the middle of the page. It must be the only thing on its line.</summary>
public sealed class CFPaperLine : Control
{
    public CFPaperLine(Control held)
    {
        held.MouseFilter = MouseFilterMode.Ignore;
        MouseFilter = MouseFilterMode.Ignore;
        AddChild(held);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        // The text gives it room as wide as itself at the start of the line, so the page is the text's own width.
        var left = Parent == null ? 0f : Math.Max(0f, (Parent.Width - finalSize.X) / 2f);
        foreach (var child in Children)
            child.Arrange(UIBox2.FromDimensions(new Vector2(left, 0), finalSize));

        return finalSize;
    }
}

/// <summary>The stains, mud and seals of a <see cref="CFPaperLookPrototype"/>, drawn on the sheet behind the words.</summary>
public sealed class CFPaperMarks : Control
{
    private readonly List<(Texture Texture, CFPaperMark Mark)> _marks = new();

    public CFPaperMarks(List<CFPaperMark> marks)
    {
        MouseFilter = MouseFilterMode.Ignore;
        var resources = IoCManager.Resolve<IResourceCache>();
        foreach (var mark in marks)
            _marks.Add((resources.GetTexture(mark.Texture), mark));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Parent is not { } sheet)
            return;

        foreach (var (texture, mark) in _marks)
        {
            // Placed by the whole sheet, not by the part inside its margins that this control is given.
            var size = (Vector2) texture.Size * mark.Scale * UIScale;
            var middle = mark.At * (Vector2) sheet.PixelSize - (Vector2) PixelPosition;
            handle.DrawTextureRect(texture, UIBox2.FromDimensions(middle - size / 2, size), mark.Tint);
        }
    }
}
