using System.Numerics;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>
/// The numbered hotbar: the deck's Custom section. Slots 1 to 10 are keys 1–0, and 11 to 20 use the same numbers with
/// whatever modifier the player bound (<see cref="CFKeyLabel"/>). Later slots have no key.
/// </summary>
public sealed class CFActionGrid : ActionButtonContainer
{
    private const int ColumnCount = CFDeckLayout.TotalColumns;

    /// <summary>The most rows the plus button can add.</summary>
    public const int MaxRows = CFDeckLayout.MaxRows;

    private readonly IInputManager _keys;
    private int _rows = 2;
    private int _columns = ColumnCount;
    private int _page;

    public CFActionGrid()
    {
        MinimumButtons = ColumnCount * MaxRows;
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        _keys = IoCManager.Resolve<IInputManager>();
        _keys.OnKeyBindingAdded += OnKeybindsChanged;
        _keys.OnKeyBindingRemoved += OnKeybindsChanged;
    }

    /// <summary>Draws the boxes of empty slots too, on a theme with a skin. Not for a ghost's few actions.</summary>
    public bool ShowEmpty { get; set; } = true;

    /// <summary>As many slots as there is room for, and never less than <see cref="LeastRows"/>. For a side bar.</summary>
    public bool Fill;

    public int LeastRows = 1;

    private float? _downHeight;
    private int _downSlots;

    /// <summary>
    /// Set for stock's layout: slots run down in this much height, then in another column, and only as many show as hold
    /// an action, with one more to drop on.
    /// </summary>
    public float? DownHeight
    {
        get => _downHeight;
        set
        {
            _downHeight = value;
            InvalidateMeasure();
        }
    }

    /// <summary>How many rows are on show. The rest stay assigned, and their keys still work.</summary>
    public int VisibleRows
    {
        get => _rows;
        set
        {
            _rows = Math.Clamp(value, 1, MaxRows);
            InvalidateMeasure();
        }
    }

    /// <summary>How many columns are on show, which the deck's dividers change.</summary>
    public int VisibleColumns
    {
        get => _columns;
        set
        {
            _columns = Math.Clamp(value, 1, ColumnCount);
            InvalidateMeasure();
        }
    }

    public int Page
    {
        get => _page;
        set
        {
            if (_page == value)
                return;

            _page = value;
            InvalidateArrange();
        }
    }

    /// <summary>Pages reach one slot past the last action, so there is always somewhere to drop a new one.</summary>
    public int SlotsInUse()
    {
        var last = -1;
        for (var i = 0; i < ChildCount; i++)
        {
            if (GetChild(i) is ActionButton { Action: not null })
                last = i;
        }

        return Math.Min(ChildCount, last + 2);
    }

    protected override string FormatKeyLabel(int index, IKeyBinding binding)
    {
        return CFKeyLabel.For(_keys, binding);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Vector2(CFDeckLayout.Slot, CFDeckLayout.Slot));

        if (_downHeight is { } height)
        {
            _downSlots = SlotsInUse();
            var (across, down) = CFDeckLayout.Down(_downSlots, height);
            return new Vector2(CFDeckLayout.Width(across), CFDeckLayout.Height(down));
        }

        if (Fill && float.IsFinite(availableSize.X))
            return new Vector2(CFDeckLayout.Width(CFDeckLayout.Fit(availableSize.X)), CFDeckLayout.Height(LeastRows));

        return new Vector2(CFDeckLayout.Width(_columns), CFDeckLayout.Height(_rows));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // A button that gains or loses its action does not ask for a new size.
        if (_downHeight != null && _downSlots != SlotsInUse())
            InvalidateMeasure();
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (_downHeight is { } height)
        {
            CFDeckLayout.ArrangeDown(this, _downSlots, CFDeckLayout.Down(_downSlots, height).Rows);
            return finalSize;
        }

        if (Fill)
        {
            _columns = CFDeckLayout.Fit(finalSize.X);
            _rows = CFDeckLayout.Fit(finalSize.Y);
        }

        CFDeckLayout.Arrange(this, _columns, _rows, _page);
        return finalSize;
    }

    private void OnKeybindsChanged(IKeyBinding _)
    {
        var keys = ContentKeyFunctions.GetHotbarBoundKeys();
        for (var i = 0; i < ChildCount && i < keys.Length; i++)
        {
            if (GetChild(i) is not ActionButton button)
                continue;

            if (_keys.TryGetKeyBinding(keys[i], out var binding))
                button.Label.Text = FormatKeyLabel(i, binding);
        }
    }
}
