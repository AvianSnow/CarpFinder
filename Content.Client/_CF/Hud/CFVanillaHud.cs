using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Controls;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>
/// What stock's own layout lacks: a strip with hit points, action diamonds and temporary hit points over the hands, and
/// room in the hands' row for the slots our inventories keep in groups of their own.
/// </summary>
public sealed class CFVanillaHud : UIWidget
{
    private const float StripWidth = 420f;

    public readonly CFHudBar HpBar = new()
    {
        Kind = CFHudBarKind.Health,
        Fill = CFHudBar.HealthFill,
        HorizontalExpand = true,
        MinHeight = 24,
    };

    public readonly CFHudBar TempBar = new()
    {
        Kind = CFHudBarKind.Shield,
        Fill = CFHudBar.TemporaryFill,
        HorizontalExpand = true,
        MinHeight = 24,
    };

    public readonly CFActionPips ActionPips = new()
    {
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(10, 0),
    };

    public readonly PanelContainer Strip;

    private readonly PanelContainer _pipPanel;

    public CFVanillaHud()
    {
        MouseFilter = MouseFilterMode.Ignore;
        LayoutContainer.SetGrowVertical(this, LayoutContainer.GrowDirection.Begin);
        _pipPanel = new PanelContainer { VerticalExpand = true, Children = { ActionPips } };
        Strip = new PanelContainer
        {
            Visible = false,
            SetWidth = StripWidth,
            HorizontalAlignment = HAlignment.Center,
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    SeparationOverride = 2,
                    Margin = new Thickness(2),
                    Children = { HpBar, _pipPanel, TempBar },
                },
            },
        };
        // For a body with no hands, whose hotbar is hidden.
        HorizontalAlignment = HAlignment.Center;
        AddChild(Strip);
    }

    /// <summary>
    /// Puts our slot groups where stock has its own: ID, belt and bag left of the hands, pockets and suit storage right.
    /// Stock claims every slot group in the hotbar as the screen opens, these with them.
    /// </summary>
    public void Dock(HotbarGui hotbar)
    {
        var row = hotbar.HandContainer.Parent!;
        var left = 0;
        foreach (var group in new[] { "CFId", "CFBelt", "CFBag" })
        {
            var container = Slots(group, 1);
            row.AddChild(container);
            container.SetPositionInParent(left++);
        }

        row.AddChild(Slots("CFPockets", 2));
        row.AddChild(Slots("CFSuitStorage", 1));
    }

    /// <summary>Shows the strip just over the hands, or at the foot of the screen for a body with none.</summary>
    public void Show(bool show, HotbarGui? hotbar)
    {
        Strip.Visible = show;
        var row = hotbar is { Visible: true } ? hotbar.HandContainer.Parent : null;
        var home = row?.Parent ?? this;
        if (Strip.Parent == home)
            return;

        Strip.Orphan();
        home.AddChild(Strip);
        if (row != null)
            Strip.SetPositionInParent(row.GetPositionInParent());
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        CFHudPalette.Changed += ApplyTheme;
        ApplyTheme();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        CFHudPalette.Changed -= ApplyTheme;
    }

    private void ApplyTheme()
    {
        Strip.PanelOverride = CFHudPalette.Skin != null ? new StyleBoxEmpty() : CFHudPalette.Frame();
        _pipPanel.PanelOverride = new StyleBoxFlat { BackgroundColor = CFHudPalette.Well };
        HpBar.ApplyTheme();
        TempBar.ApplyTheme();
    }

    private static ItemSlotButtonContainer Slots(string group, int columns)
    {
        return new ItemSlotButtonContainer { SlotGroup = group, MaxColumns = columns, VerticalAlignment = VAlignment.Bottom };
    }
}
