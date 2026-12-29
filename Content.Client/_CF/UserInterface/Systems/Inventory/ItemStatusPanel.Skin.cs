using Content.Client.CF.Hud;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Inventory.Controls;

/// <summary>The name of what a hand holds, on the UI theme's own small panel when it has a skin.</summary>
public sealed partial class ItemStatusPanel
{
    private PanelContainer? _cfPanel;
    private PanelContainer? _cfInUse;

    protected override void EnteredTree()
    {
        base.EnteredTree();
        CFHudPalette.Changed += CFDress;
        CFDress();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        CFHudPalette.Changed -= CFDress;
    }

    private void CFDress()
    {
        _cfPanel?.Orphan();
        _cfPanel = null;
        _cfInUse?.Orphan();
        _cfInUse = null;

        var skin = CFHudPalette.Skin;
        // The stock pictures stay set, because SetSide writes to them.
        Panel.Visible = skin == null;
        HighlightPanel.ModulateSelfOverride = skin == null ? null : Color.Transparent;
        if (skin == null)
            return;

        _cfPanel = new PanelContainer { PanelOverride = CFHudPalette.Small() };
        AddChild(_cfPanel);
        _cfPanel.SetPositionFirst();
        _cfInUse = new PanelContainer { PanelOverride = CFHudPalette.Box(skin.Selected), Visible = HighlightPanel.Visible };
        AddChild(_cfInUse);
    }

    /// <summary>Stock shows and hides its own marker, which the skin's follows.</summary>
    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_cfInUse != null)
            _cfInUse.Visible = HighlightPanel.Visible;
    }
}
