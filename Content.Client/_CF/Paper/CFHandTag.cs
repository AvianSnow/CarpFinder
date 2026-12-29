using System.Numerics;
using System.Text;
using Content.Shared.CF.Paper;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Paper;

/// <summary>
/// <c>[hand="Quill"]</c>: writing in a <see cref="CFPaperHandPrototype"/>, at its own size or a given <c>size</c>.
/// </summary>
public sealed partial class CFHandTag : IMarkupTagHandler
{
    private const int MinSize = 10;
    private const int MaxSize = 40;

    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Text is drawn every frame, and each font made is a new handle.</summary>
    private readonly Dictionary<(ResPath, int), Font> _fonts = new();

    public string Name => "hand";

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        if (node.Value.StringValue is not { } id || !_prototypes.TryIndex<CFPaperHandPrototype>(id, out var hand))
        {
            context.Font.Push(context.Font.Peek());
            return;
        }

        var size = hand.Size;
        if (node.Attributes.TryGetValue("size", out var asked) && asked.LongValue is { } value)
            size = (int) Math.Clamp(value, MinSize, MaxSize);

        if (!_fonts.TryGetValue((hand.Font, size), out var font))
        {
            // What a hand cannot write, such as a tick box, comes from the printed font.
            font = new StackedFont(new VectorFont(_resources.GetResource<FontResource>(hand.Font), size),
                new VectorFont(_resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), size * 2 / 3));
            _fonts[(hand.Font, size)] = font;
        }

        context.Font.Push(font);
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }
}

/// <summary><c>[strike]</c>: words crossed out.</summary>
public sealed class CFStrikeTag : IMarkupTagHandler
{
    public string Name => "strike";

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Push(new CFLinedFont(context.Font.Peek(), CFFontLine.Through));
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }
}

/// <summary><c>[underline]</c>: words with a line under them.</summary>
public sealed class CFUnderlineTag : IMarkupTagHandler
{
    public string Name => "underline";

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Push(new CFLinedFont(context.Font.Peek(), CFFontLine.Under));
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }
}

public enum CFFontLine : byte
{
    Through,
    Under,
}

/// <summary>Another font with a pen line drawn along it. As a font it wraps and follows the writing by itself.</summary>
public sealed class CFLinedFont(Font inner, CFFontLine line) : Font
{
    public override int GetAscent(float scale) => inner.GetAscent(scale);
    public override int GetHeight(float scale) => inner.GetHeight(scale);
    public override int GetDescent(float scale) => inner.GetDescent(scale);
    public override int GetLineHeight(float scale) => inner.GetLineHeight(scale);

    public override CharMetrics? GetCharMetrics(Rune rune, float scale, bool fallback = true)
    {
        return inner.GetCharMetrics(rune, scale, fallback);
    }

    public override float DrawChar(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale, Color color,
        bool fallback = true)
    {
        var advance = inner.DrawChar(handle, rune, baseline, scale, color, fallback);
        if (advance <= 0f)
            return advance;

        var ascent = inner.GetAscent(scale);
        var from = baseline + new Vector2(0f, line == CFFontLine.Through ? -ascent * 0.24f : ascent * 0.14f);
        var to = from + new Vector2(advance, 0f);
        // Each letter bends the line a little, always the same way, so the pen looks unsteady and does not shimmer.
        var bend = from + new Vector2(advance / 2f, (rune.Value % 3 - 1) * scale);
        for (var pass = 0f; pass < 2f * scale; pass++)
        {
            var down = new Vector2(0f, pass);
            handle.DrawLine(from + down, bend + down, color);
            handle.DrawLine(bend + down, to + down, color);
        }

        return advance;
    }

    public override float DrawCharOutline(DrawingHandleBase handle, Rune rune, Vector2 baseline, float scale,
        TextOutline outline, bool fallback = true)
    {
        return inner.DrawCharOutline(handle, rune, baseline, scale, outline, fallback);
    }
}
