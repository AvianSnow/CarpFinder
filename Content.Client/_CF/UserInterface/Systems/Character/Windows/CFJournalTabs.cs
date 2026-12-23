using System.Numerics;
using Content.Client.CF.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Character.Windows;

/// <summary>Turns the character panel under the stationary tab strip on user selection.</summary>
public sealed class CFJournalTabs : TabContainer
{
    private const float Duration = 0.48f;

    private IRenderTexture? _before;
    private IRenderTexture? _after;
    private int _from;
    private int _to = -1;
    private float _elapsed;
    private Vector2i _size;
    private int _top;

    public Control? TurnShield { get; set; }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        var old = CurrentTab;
        base.KeyBindDown(args);
        if (old == CurrentTab)
            return;

        StopTurn();
        _top = GetChild(old).PixelPosition.Y;
        _size = new Vector2i(PixelWidth, PixelHeight - _top);
        if (_size.X <= 0 || _size.Y <= 0 || _top <= 0)
            return;

        _from = old;
        _to = CurrentTab;
        if (TurnShield != null)
        {
            TurnShield.Margin = new Thickness(0, _top / UIScale, 0, 0);
            TurnShield.Visible = true;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_to < 0)
            return;

        if (_before != null)
            _elapsed += args.DeltaSeconds;

        if (CurrentTab != _to || !GetTabVisible(_from) || _elapsed >= Duration ||
            PixelWidth != _size.X || PixelHeight != _size.Y + _top)
            StopTurn();
    }

    protected override void ExitedTree()
    {
        StopTurn();
        base.ExitedTree();
    }

    private void StopTurn()
    {
        _to = -1;
        _elapsed = 0;
        _before?.Dispose();
        _after?.Dispose();
        _before = _after = null;
        if (TurnShield != null)
            TurnShield.Visible = false;
    }

    protected override void RenderChildOverride(ref ControlRenderArguments args, int childIndex, Vector2i position)
    {
        if (_to != CurrentTab || childIndex != _to)
        {
            base.RenderChildOverride(ref args, childIndex, position);
            return;
        }

        var handle = args.Handle;
        if (_before == null || _after == null)
        {
            // The old tab still has its last layout. Only expose it during the offscreen draw.
            var old = GetChild(_from);
            old.Visible = true;
            try
            {
                _before = Capture(handle, old);
            }
            finally
            {
                old.Visible = false;
            }
            _after = Capture(handle, GetChild(_to));
        }

        var origin = position - GetChild(_to).PixelPosition + new Vector2i(0, _top);
        var bounds = UIBox2i.FromDimensions(origin, _size);
        if (args.ScissorBox is { } parent && !parent.Intersects(bounds))
            return;

        handle.SetScissor(args.ScissorBox?.Intersection(bounds) ?? bounds);
        DrawTurn(handle.DrawingHandleScreen, origin, _before.Texture, _after.Texture);
        handle.SetScissor(args.ScissorBox);
    }

    private IRenderTexture Capture(IRenderHandle handle, Control panel)
    {
        TryGetStyleProperty<StyleBox>(StylePropertyPanelStyleBox, out var style);
        var paper = (PanelStyleBoxOverride ?? style) switch
        {
            StyleBoxFlat flat => flat.BackgroundColor,
            CFFlatBox.ChamferedBox chamfered => chamfered.BackgroundColor,
            _ => Color.FromHex("#2A211A"),
        };
        var target = IoCManager.Resolve<IClyde>().CreateRenderTarget(_size,
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, true),
            new TextureSampleParameters { Filter = true }, nameof(CFJournalTabs));
        handle.RenderInRenderTarget(target, () =>
        {
            handle.SetScissor(null);
            UserInterfaceManager.RenderControl(handle, panel, panel.PixelPosition - new Vector2i(0, _top));
        }, paper);
        return target;
    }

    private void DrawTurn(DrawingHandleScreen screen, Vector2 origin, Texture before, Texture after)
    {
        var forward = _to > _from;
        var half = _size.X / 2f;
        var height = _size.Y;
        var center = origin.X + half;
        var t = (1 - MathF.Cos(MathF.PI * _elapsed / Duration)) / 2;
        var lift = MathF.Sin(MathF.PI * t);
        var direction = forward ? 1 : -1;
        var shade = 1 - lift * 0.28f;
        var dim = new Color(shade, shade, shade);
        var left = new UIBox2(0, 0, half, height);
        var right = new UIBox2(half, 0, _size.X, height);
        screen.DrawTextureRectRegion(forward ? before : after, left.Translated(origin), left, dim);
        screen.DrawTextureRectRegion(forward ? after : before, right.Translated(origin), right, dim);

        // Integrate the bend from the spine outward. Each strip switches faces
        // as its tangent passes vertical, keeping text upright on the reverse.
        const int strips = 128;
        var width = half / strips;
        var x = center;
        var depth = 0f;
        for (var i = 0; i < strips; i++)
        {
            var u = (i + 0.5f) / strips;
            var angle = MathF.PI * t + 0.58f * lift * (0.5f - u);
            var cosine = MathF.Cos(angle);
            var end = x + direction * width * cosine;
            depth += width * MathF.Sin(angle);
            var reverse = cosine < 0;
            var source = forward != reverse ? half + i * width : half - (i + 1) * width;
            var region = new UIBox2(source, 0, source + width, height);
            var rise = depth * 0.06f;
            var rect = new UIBox2(MathF.Min(x, end), origin.Y - rise,
                MathF.Max(x, end) + 0.5f, origin.Y + height + rise);
            var light = 1 - lift * (0.22f - 0.2f * u);
            screen.DrawTextureRectRegion(reverse ? after : before, rect, region, new Color(light, light, light));
            x = end;
        }
    }
}
