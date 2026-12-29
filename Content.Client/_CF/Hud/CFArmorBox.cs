using System.Numerics;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Hud;

/// <summary>
/// Armor Class. What a raised shield or a spell adds right now shows beside it in green or red. While off-guard, the
/// normal value is struck through and the lower one drawn in red.
/// </summary>
public sealed class CFArmorBox : Control
{
    private const string FontPath = "/Fonts/NotoSans/NotoSans-Bold.ttf";
    private static readonly Color DefaultBack = new(12, 12, 16, 230);
    private static readonly Color DefaultInk = new(232, 206, 140);
    private static readonly Color DefaultStruck = new(196, 196, 196);
    private static readonly Color OffGuard = new(220, 48, 48);

    private const string ShieldPath = "/Textures/_CF/Interface/Pack/Bars/shield_icon.png";
    private const float ShieldScale = 2f;

    private readonly Font _font;
    private Texture? _shield;
    private Color _ink = DefaultInk;
    private Color _plain = Color.White;
    private Color _struck = DefaultStruck;
    private int _armorClass = 10;
    private int _modifier;
    private bool _offGuard;

    public CFArmorBox()
    {
        _font = new VectorFont(IoCManager.Resolve<IResourceCache>().GetResource<FontResource>(FontPath), 14);
        MinSize = new Vector2(100f, 26f);
        MouseFilter = MouseFilterMode.Stop;
    }

    /// <summary>Takes the colours of the UI theme again. A theme with a skin has a shield in place of the box.</summary>
    public void ApplyTheme()
    {
        var proto = CFHudPalette.Theme?.Proto;
        _shield = proto?.Skin == null ? null : IoCManager.Resolve<IResourceCache>().GetTexture(ShieldPath);
        _ink = proto?.Skin?.Gold ?? DefaultInk;
        _plain = proto?.Skin == null ? Color.White : proto.Text;
        _struck = proto?.Skin == null ? DefaultStruck : proto.TextMuted;
        MinHeight = _shield == null ? 26f : 36f;
    }

    public void Set(int armorClass, int modifier, bool offGuard)
    {
        _armorClass = armorClass;
        _modifier = modifier;
        _offGuard = offGuard;

        var total = armorClass + modifier;
        ToolTip = offGuard
            ? Loc.GetString("cf-hud-ac-tooltip-off-guard", ("ac", total), ("reduced", total - CFFlanking.OffGuardAcPenalty))
            : Loc.GetString("cf-hud-ac-tooltip", ("ac", total));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = PixelSizeBox;
        var start = 6f * UIScale;
        if (_shield == null)
        {
            handle.DrawRect(box, DefaultBack);
            handle.DrawRect(box, _ink, filled: false);
        }
        else
        {
            var size = (Vector2) _shield.Size * ShieldScale * UIScale;
            handle.DrawTextureRect(_shield, UIBox2.FromDimensions(new Vector2(0, (box.Height - size.Y) / 2f), size));
            start += size.X;
        }

        var label = Loc.GetString("cf-hud-ac");
        var labelSize = handle.GetDimensions(_font, label, UIScale);
        handle.DrawString(_font, new Vector2(start, (box.Height - labelSize.Y) / 2f), label, UIScale, _ink);

        var gap = 6f * UIScale;
        var x = box.Width - 6f * UIScale;
        var total = _armorClass + _modifier;
        if (_offGuard)
        {
            x = DrawRight(handle, x, box, (total - CFFlanking.OffGuardAcPenalty).ToString(), OffGuard, false) - gap;
            DrawRight(handle, x, box, total.ToString(), _struck, true);
            return;
        }

        if (_modifier != 0)
            x = DrawRight(handle, x, box, CFSkills.FormatSigned(_modifier), CFHudColors.ForBonus(_modifier) ?? _plain, false) - gap;

        DrawRight(handle, x, box, _armorClass.ToString(), _plain, false);
    }

    /// <returns>The left edge of what was drawn.</returns>
    private float DrawRight(DrawingHandleScreen handle, float right, UIBox2 box, string text, Color color, bool struck)
    {
        var size = handle.GetDimensions(_font, text, UIScale);
        var at = new Vector2(right - size.X, (box.Height - size.Y) / 2f);
        handle.DrawString(_font, at, text, UIScale, color);
        if (struck)
        {
            var y = at.Y + size.Y * 0.55f;
            handle.DrawLine(new Vector2(at.X, y), new Vector2(right, y), color);
        }

        return at.X;
    }
}
