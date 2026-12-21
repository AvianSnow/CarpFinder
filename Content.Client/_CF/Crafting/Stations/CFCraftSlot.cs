using System.Numerics;
using Content.Client.CF.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Crafting.Stations;

/// <summary>One material at a station: its sprite in a brass frame and how many, dimmed while it is not on the bench.</summary>
public sealed class CFCraftSlot : PanelContainer
{
    public const float SlotSize = 48;

    public bool Missing { get; }

    public CFCraftSlot(EntProtoId? icon, int count, string title, bool missing)
    {
        Missing = missing;
        StyleClasses.Add(CFStyleClass.CraftSlot);
        SetSize = new Vector2(SlotSize, SlotSize);
        ToolTip = title;
        MouseFilter = MouseFilterMode.Stop;
        Modulate = missing ? Color.White.WithAlpha(0.35f) : Color.White;

        var view = new EntityPrototypeView { Scale = new Vector2(1.25f, 1.25f), HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center };
        view.SetPrototype(icon);
        AddChild(view);

        if (count > 1)
        {
            AddChild(new Label
            {
                Text = count.ToString(),
                HorizontalAlignment = HAlignment.Right,
                VerticalAlignment = VAlignment.Bottom,
            });
        }
    }
}
