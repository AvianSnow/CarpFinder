// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its colour picker.
// Changed for CarpFinder: the grid under it holds colours the player saved, kept between sessions,
// where Starlight's holds the session's recent colours.
using System.Globalization;
using System.Numerics;
using Content.Client.CF.UserInterface.Controls;
using Content.Shared.CF;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.CF.UserInterface.ColorPicker;

/// <summary>
/// The colour models the picker can show numbers for. The square and hue bar stay the same in every mode.
/// </summary>
public enum CFColorPickerMode
{
    Rgb,
    Hsv,
    Hsl,
    Grayscale,
}

/// <summary>
/// A colour picker: a saturation and value square, a hue bar, sliders with numbers, a hex box, and a grid of
/// saved colours shared by every picker.
/// </summary>
public sealed class CFColorPicker : BoxContainer
{
    private const int SquareSize = 150;
    private const int HueBarWidth = 16;
    private const int SwatchHeight = 14;
    private const int SavedColumns = 8;

    private readonly IConfigurationManager _cfg;
    private readonly CFSaturationValueBox _square;
    private readonly CFHueBar _hueBar;
    private readonly PanelContainer _swatch;
    private readonly LineEdit _hexEdit;
    private readonly CFSegmentedButtons _modeButtons = new();
    private readonly BoxContainer _channels = new()
    {
        Orientation = LayoutOrientation.Vertical,
        SeparationOverride = 4,
        HorizontalExpand = true,
    };
    private readonly List<ChannelRow> _rows = new();
    private readonly List<CFColorSwatch> _saved = new();

    private CFColorPickerMode _mode;
    private Func<Color, Color>? _constrain;
    private bool _syncingRows;
    private bool _syncingHex;

    private float _hue;
    private float _saturation;
    private float _value = 1f;
    private float _alpha = 1f;

    private sealed record ChannelRow(Slider Slider, LineEdit Edit, Func<float> Get);

    /// <summary>
    /// Raised when the player changes the colour, not when <see cref="Color"/> is set.
    /// </summary>
    public event Action<Color>? OnColorChanged;

    /// <summary>
    /// Brings any colour to the nearest one that is allowed, such as a skin colour within a species' range.
    /// Colours it would change are darkened in the picker and cannot be picked.
    /// </summary>
    public Func<Color, Color>? Constrain
    {
        get => _constrain;
        set
        {
            _constrain = value;
            AllowedPredicate = value == null ? null : IsAllowed;
            _square.Invalidate();
            _hueBar.RefreshTexture();
            RefreshSaved();
            Sync(raise: false);
        }
    }

    public Color Color
    {
        get => Color.FromHsv(new Vector4(_hue, _saturation, _value, _alpha));
        set
        {
            SetState(value);
            Sync(raise: false);
        }
    }

    internal Func<Color, bool>? AllowedPredicate { get; private set; }

    public CFColorPicker()
    {
        _cfg = IoCManager.Resolve<IConfigurationManager>();

        // Stacked, so it fits a side panel.
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;

        _square = new CFSaturationValueBox(this)
        {
            SetSize = new Vector2(SquareSize, SquareSize),
            VerticalAlignment = VAlignment.Top,
            HorizontalAlignment = HAlignment.Left,
        };
        _hueBar = new CFHueBar(this, HueBarWidth)
        {
            SetSize = new Vector2(HueBarWidth, SquareSize),
            VerticalAlignment = VAlignment.Top,
            HorizontalAlignment = HAlignment.Left,
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Top,
            Children = { _square, _hueBar },
        });

        _swatch = new PanelContainer
        {
            MinSize = new Vector2(0, SwatchHeight),
            HorizontalExpand = true,
            PanelOverride = CFColorPickerStyles.Filled(Color.White),
        };
        AddChild(_swatch);

        var savedMode = (CFColorPickerMode) _cfg.GetCVar(CFCVars.ColorPickerMode);
        _mode = Enum.IsDefined(savedMode) ? savedMode : CFColorPickerMode.Hsv;
        _modeButtons.AddItem(Loc.GetString("cf-color-picker-mode-rgb"), (int) CFColorPickerMode.Rgb);
        _modeButtons.AddItem(Loc.GetString("cf-color-picker-mode-hsv"), (int) CFColorPickerMode.Hsv);
        _modeButtons.AddItem(Loc.GetString("cf-color-picker-mode-hsl"), (int) CFColorPickerMode.Hsl);
        _modeButtons.AddItem(Loc.GetString("cf-color-picker-mode-grayscale"), (int) CFColorPickerMode.Grayscale);
        _modeButtons.SelectId((int) _mode);
        _modeButtons.OnItemSelected += args =>
        {
            _mode = (CFColorPickerMode) args.Id;
            _cfg.SetCVar(CFCVars.ColorPickerMode, args.Id);
            _cfg.SaveToFile();
            BuildChannels();
        };
        AddChild(_modeButtons);
        AddChild(_channels);

        _hexEdit = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = "#RRGGBB",
        };
        _hexEdit.OnTextEntered += _ => CommitHex();
        _hexEdit.OnFocusExit += _ => CommitHex();
        AddChild(_hexEdit);

        AddChild(new Label { Text = Loc.GetString("cf-color-picker-saved"), StyleClasses = { "LabelSubText" } });
        var grid = new GridContainer
        {
            Columns = SavedColumns,
            HSeparationOverride = 2,
            VSeparationOverride = 2,
        };
        for (var i = 0; i < CFSavedColors.Capacity; i++)
        {
            var swatch = new CFColorSwatch(this, i);
            _saved.Add(swatch);
            grid.AddChild(swatch);
        }
        AddChild(grid);

        BuildChannels();
        RefreshSaved();
        Sync(raise: false);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(CFCVars.ColorPickerSaved, OnSavedChanged);
        RefreshSaved();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(CFCVars.ColorPickerSaved, OnSavedChanged);
    }

    #region Saved colours

    private void OnSavedChanged(string _) => RefreshSaved();

    private void RefreshSaved()
    {
        var slots = CFSavedColors.Read(_cfg);
        for (var i = 0; i < _saved.Count; i++)
        {
            var color = slots[i];
            _saved[i].Set(color, color is not { } saved || IsAllowed(saved));
        }
    }

    internal void SaveTo(int slot) => CFSavedColors.Set(_cfg, slot, Color);

    internal void ClearSlot(int slot) => CFSavedColors.Set(_cfg, slot, null);

    /// <summary>
    /// Takes a colour as the player's pick, from a saved slot.
    /// </summary>
    internal void Use(Color color)
    {
        SetState(color.WithAlpha(_alpha));
        Sync(raise: true);
    }

    #endregion

    #region Channels

    private void BuildChannels()
    {
        _channels.RemoveAllChildren();
        _rows.Clear();
        switch (_mode)
        {
            case CFColorPickerMode.Rgb:
                AddChannel("R", 255, () => Color.R * 255, v => Use(new Color(v / 255, Color.G, Color.B, _alpha)));
                AddChannel("G", 255, () => Color.G * 255, v => Use(new Color(Color.R, v / 255, Color.B, _alpha)));
                AddChannel("B", 255, () => Color.B * 255, v => Use(new Color(Color.R, Color.G, v / 255, _alpha)));
                break;
            case CFColorPickerMode.Hsv:
                AddChannel("H", 360, () => _hue * 360, v => SetHue(v / 360));
                AddChannel("S", 100, () => _saturation * 100, v => SetSaturationValue(v / 100, _value));
                AddChannel("V", 100, () => _value * 100, v => SetSaturationValue(_saturation, v / 100));
                break;
            case CFColorPickerMode.Hsl:
                // Hue comes from the picker's own state, so it survives greys, where HSL has no hue.
                AddChannel("H", 360, () => _hue * 360, v => SetHue(v / 360));
                AddChannel("S", 100, () => Color.ToHsl(Color).Y * 100, v => SetHsl(1, v / 100));
                AddChannel("L", 100, () => Color.ToHsl(Color).Z * 100, v => SetHsl(2, v / 100));
                break;
            case CFColorPickerMode.Grayscale:
                AddChannel("L", 255, () => Luma(Color) * 255, v => Use(new Color(v / 255, v / 255, v / 255, _alpha)));
                break;
        }

        UpdateChannels();
    }

    private void AddChannel(string label, float max, Func<float> get, Action<float> set)
    {
        var slider = new Slider { MinValue = 0, MaxValue = max, HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        var edit = new LineEdit { SetWidth = 44 };
        var row = new ChannelRow(slider, edit, get);

        slider.OnValueChanged += _ =>
        {
            if (!_syncingRows)
                set(slider.Value);
        };

        void Commit()
        {
            if (_syncingRows)
                return;

            if (float.TryParse(edit.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                set(Math.Clamp(value, 0, max));

            UpdateChannels();
        }

        edit.OnTextEntered += _ => Commit();
        edit.OnFocusExit += _ => Commit();

        _rows.Add(row);
        _channels.AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children =
            {
                new Label { Text = label, MinSize = new Vector2(12, 0), VerticalAlignment = VAlignment.Center },
                slider,
                edit,
            },
        });
    }

    private void UpdateChannels()
    {
        _syncingRows = true;
        foreach (var row in _rows)
        {
            var value = row.Get();
            row.Slider.Value = value;
            if (!row.Edit.HasKeyboardFocus())
                row.Edit.Text = MathF.Round(value).ToString(CultureInfo.InvariantCulture);
        }
        _syncingRows = false;
    }

    private void SetHsl(int channel, float value)
    {
        var hsl = Color.ToHsl(Color);
        hsl.X = _hue;
        if (channel == 1)
            hsl.Y = Math.Clamp(value, 0f, 1f);
        else
            hsl.Z = Math.Clamp(value, 0f, 1f);

        Use(Color.FromHsl(hsl));
    }

    private static float Luma(Color color)
    {
        return 0.299f * color.R + 0.587f * color.G + 0.114f * color.B;
    }

    #endregion

    internal void SetSaturationValue(float saturation, float value)
    {
        _saturation = Math.Clamp(saturation, 0f, 1f);
        _value = Math.Clamp(value, 0f, 1f);
        Sync(raise: true);
    }

    internal void SetHue(float hue)
    {
        _hue = Math.Clamp(hue, 0f, 1f);
        Sync(raise: true);
    }

    /// <summary>
    /// Whether <see cref="Constrain"/> leaves this colour as it is.
    /// </summary>
    internal bool IsAllowed(Color color)
    {
        if (_constrain is not { } constrain)
            return true;

        var clamped = constrain(color);
        return MathF.Abs(clamped.R - color.R) < 0.005f
            && MathF.Abs(clamped.G - color.G) < 0.005f
            && MathF.Abs(clamped.B - color.B) < 0.005f;
    }

    private void CommitHex()
    {
        if (_syncingHex)
            return;

        if (!Color.TryFromHex(_hexEdit.Text, out var color))
        {
            UpdateHexText();
            return;
        }

        // Nothing typed anew: leaving the box must not count as a pick.
        if (color.WithAlpha(1f).ToHexNoAlpha() == Color.ToHexNoAlpha())
            return;

        Use(color);
    }

    /// <summary>
    /// Takes a colour into the picker's own hue, saturation and value. A grey keeps the hue it had, and black
    /// the saturation, so the markers do not jump.
    /// </summary>
    private void SetState(Color color)
    {
        var hsv = Color.ToHsv(color);
        if (hsv.Y > 0)
            _hue = hsv.X;
        if (hsv.Z > 0)
            _saturation = hsv.Y;
        _value = hsv.Z;
        _alpha = hsv.W;
    }

    private void Sync(bool raise)
    {
        var picked = Color;
        if (_constrain is { } constrain)
        {
            var constrained = constrain(picked);
            if (constrained != picked)
            {
                SetState(constrained);
                picked = constrained;
            }
        }

        _swatch.PanelOverride = CFColorPickerStyles.Filled(picked.WithAlpha(1f));
        SyncMarkers();
        UpdateHexText();

        if (raise)
            OnColorChanged?.Invoke(picked);
    }

    private void UpdateHexText()
    {
        _syncingHex = true;
        _hexEdit.Text = Color.ToHexNoAlpha();
        _syncingHex = false;
    }

    internal void SyncMarkers()
    {
        _square.UpdateFor(_hue, _saturation, _value);
        _hueBar.UpdateFor(_hue);
        UpdateChannels();
    }
}
