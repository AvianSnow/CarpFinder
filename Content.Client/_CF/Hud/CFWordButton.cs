using System.Numerics;
using Content.Client.Resources;
using Content.Shared.CF.Actions;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>An action as a word on a button, for the Rack layout. One gold dot under the word for each action it costs.</summary>
public sealed class CFWordButton : ContainerButton
{
    private const string FontPath = "/Fonts/NotoSans/NotoSans-Bold.ttf";
    private const float Dot = 4f;

    private static Font? _font;

    private readonly Label _label;
    private Color _gold = Color.Gold;

    public readonly EntityUid Action;

    /// <summary>How many dots to draw.</summary>
    public int Cost;

    public CFWordButton(EntityUid action, string name, string description)
    {
        Action = action;
        ToolTip = $"{name}\n{description}";
        HorizontalExpand = true;
        MinHeight = 34f;
        _font ??= IoCManager.Resolve<IResourceCache>().GetFont(FontPath, 9);
        _label = new Label
        {
            Text = name,
            FontOverride = _font,
            ClipText = true,
            Align = Label.AlignMode.Center,
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 0, 5),
        };
        AddChild(_label);
        ApplyTheme();
        DrawModeChanged();
    }

    /// <summary>The dots for a cost icon. One to three is drawn as three.</summary>
    public static int Dots(CFCostIcon cost)
    {
        return cost switch
        {
            CFCostIcon.One => 1,
            CFCostIcon.Two => 2,
            CFCostIcon.Three or CFCostIcon.Variable => 3,
            _ => 0,
        };
    }

    public void ApplyTheme()
    {
        var proto = CFHudPalette.Theme?.Proto;
        var skin = proto?.Skin;
        _gold = skin?.Gold ?? Color.Gold;
        _label.FontColorOverride = skin?.ButtonText ?? Color.White;

        StyleBox box;
        if (skin?.ButtonPressed is { } picture)
            box = CFHudPalette.Box(picture);
        else
            box = new StyleBoxFlat
            {
                BackgroundColor = proto?.SecondaryAccent ?? new Color(140, 59, 46),
                BorderColor = proto?.Border ?? new Color(96, 96, 104),
                BorderThickness = new Thickness(1),
            };

        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 3);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 2);
        StyleBoxOverride = box;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        ModulateSelfOverride = DrawMode switch
        {
            DrawModeEnum.Hover => Color.White,
            DrawModeEnum.Pressed => new Color(0.6f, 0.6f, 0.6f),
            DrawModeEnum.Disabled => new Color(0.4f, 0.4f, 0.4f),
            _ => new Color(0.85f, 0.85f, 0.85f),
        };
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = Dot * UIScale;
        var step = size * 2f;
        var x = (PixelWidth - step * Cost + size) / 2f;
        var y = PixelHeight - size - 6f * UIScale;
        for (var i = 0; i < Cost; i++)
            handle.DrawRect(UIBox2.FromDimensions(x + i * step, y, size, size), _gold);
    }
}
