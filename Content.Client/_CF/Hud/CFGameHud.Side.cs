using System.Linq;
using System.Numerics;
using Content.Client.UserInterface;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Inventory;
using Content.Client.UserInterface.Systems.Inventory.Controls;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.Input;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Hud;

/// <summary>
/// The HUD as a bar down the left side of the screen (<see cref="Side.CFSideGameScreen"/>). The same parts as the bottom
/// bar, in framed sections one above another, so whatever fills the HUD does not need to know which it is.
/// </summary>
public sealed partial class CFGameHud
{
    private const string IconFontPath = "/Fonts/_CF/FontAwesome/fa-solid-900.ttf";
    private const string IconOpen = "\uf0d7";
    private const string IconFolded = "\uf0da";

    /// <summary>A screen lower than this has no room for everything at once.</summary>
    private const float ShortScreen = 960f;

    /// <summary>Beside the hands whether the gear is folded or not, since they are used all the time.</summary>
    private static readonly string[] Handy = { "belt", "back", "suitstorage" };

    /// <summary>The rest of what is worn, from the head down.</summary>
    private static readonly string[] Worn =
    {
        "head", "eyes", "ears", "mask", "neck",
        "outerClothing", "jumpsuit", "gloves", "shoes", "id",
        "pocket1", "pocket2",
    };

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly List<ItemSlotButtonContainer> _places = new();
    private readonly List<PanelContainer> _sections = new();
    private readonly List<Control> _combatantOnly = new();

    private ScreenType? _side;
    private InventoryGui? _inventory;
    private AlertsUI? _alerts;
    private PanelContainer _ribbon = default!;
    private Label _name = default!;
    private Label _summary = default!;
    private Label _foldIcon = default!;
    private SpriteView _portrait = default!;
    private Control? _gear;

    /// <summary>Whether the worn gear is unfolded.</summary>
    public bool GearOpen => _gear is { Visible: true };

    /// <summary>
    /// Takes the bottom bar apart and lays its parts out for a side layout, for good: each screen has a HUD of its own. In Two Sides the deck is left for
    /// the screen to put on the right.
    /// </summary>
    public void UseSide(ScreenType layout, AlertsUI alerts, InventoryGui inventory)
    {
        _side = layout;
        _alerts = alerts;
        _inventory = inventory;

        foreach (var part in new Control[] { Armor, Defenses, Status, HpBar, TempBar, PipPanel, Hands, StatusPanelLeft, StatusPanelRight, Deck, alerts })
            part.Orphan();

        RemoveAllChildren();
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        HorizontalAlignment = HAlignment.Stretch;
        VerticalAlignment = VAlignment.Stretch;
        HorizontalExpand = true;
        VerticalExpand = true;

        Status.Wrap();
        Status.HorizontalExpand = true;
        alerts.AlertContainer.FillWidth = true;
        alerts.HorizontalExpand = true;
        alerts.MinHeight = CFAlertGrid.Cell;
        Hands.ColumnLimit = 2;
        Defenses.HorizontalAlignment = HAlignment.Left;

        _name = new Label { Align = Label.AlignMode.Center, ClipText = true, HorizontalExpand = true };
        _summary = new Label { ClipText = true, StyleClasses = { "LabelSubText" } };
        _ribbon = new PanelContainer { Children = { _name } };
        _portrait = new SpriteView
        {
            Stretch = SpriteView.StretchMode.None,
            OverrideDirection = Direction.South,
            RectClipContent = true,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };

        switch (layout)
        {
            case ScreenType.Rack:
                BuildRack();
                break;
            case ScreenType.FullView:
                BuildFullView();
                break;
            default:
                BuildTwoSides();
                break;
        }

        inventory.Visible = false;
        inventory.InventoryHotbar.Visible = OpenLayouts().Contains(layout.ToString());
        _gear!.Visible = inventory.InventoryHotbar.Visible;
        ApplyTheme();

        // The engine makes every screen as the client starts. Only the one in use may hold these: it claims them as it opens.
        ReleasePlaces();
    }

    private void BuildRack()
    {
        SetPortrait(4f);
        Section(Column(6,
            _ribbon,
            Row(8,
                CombatantOnly(new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, Children = { Armor, Defenses } }),
                Expand(_portrait))));
        Section(Body());
        Section(Gear(Flow(Worn)));
        Section(Column(4, Health(), HandRow(Handy)));
        Deck.UseSideBar(CFDeckShape.Words);
        AddChild(Deck);
    }

    private void BuildFullView()
    {
        SetPortrait(3f);
        _name.Orphan();
        _name.Align = Label.AlignMode.Left;
        Defenses.Columns = 6;
        Defenses.VerticalAlignment = VAlignment.Center;
        Armor.VerticalAlignment = VAlignment.Center;
        Section(Column(6,
            Row(8, _portrait, Expand(Column(2, _name, _summary, Health()))),
            CombatantOnly(Row(8, Armor, Defenses)),
            Body()));
        Deck.UseSideBar(CFDeckShape.Column);
        AddChild(Deck);
        Section(HandRow(Handy));
        Section(Gear(Flow(Worn)));
    }

    private void BuildTwoSides()
    {
        SetPortrait(4f);
        Section(Column(6, _ribbon, Gear(Doll())));
        Section(Column(4, Health(), HandRow(Handy.Take(2).ToArray())));
        var body = Section(Column(6, CombatantOnly(Row(10, Armor, Defenses)), Body()));
        body.VerticalExpand = true;
        Deck.UseSideBar(CFDeckShape.Column);
    }

    private void SetPortrait(float scale)
    {
        _portrait.Scale = new Vector2(scale, scale);
        _portrait.SetSize = new Vector2(32f, 32f) * scale;
    }

    /// <summary>What is happening to the character: its conditions, then every alert, such as hunger, thirst or sleep.</summary>
    private Control Body()
    {
        return Column(4, Status, _alerts!);
    }

    private Control Health()
    {
        TempBar.HorizontalExpand = true;
        return CombatantOnly(Column(2, HpBar, Row(2, TempBar, PipPanel)));
    }

    /// <summary>The hands between the belt and the bag, with what each holds written below.</summary>
    private Control HandRow(string[] handy)
    {
        var row = Row(2, Place(handy[0]), Hands);
        for (var i = 1; i < handy.Length; i++)
            row.AddChild(Place(handy[i]));

        row.HorizontalAlignment = HAlignment.Center;
        foreach (var panel in new[] { StatusPanelRight, StatusPanelLeft })
        {
            panel.SetWidth = float.NaN;
            panel.Margin = default;
            panel.HorizontalAlignment = HAlignment.Stretch;
            panel.HorizontalExpand = true;
        }

        return Column(2, row, Row(2, StatusPanelRight, StatusPanelLeft));
    }

    /// <summary>A heading that folds what is under it. The inventory key does the same.</summary>
    private Control Gear(Control gear)
    {
        _gear = gear;
        _foldIcon = new Label
        {
            FontOverride = new VectorFont(_cache.GetResource<FontResource>(IconFontPath), 12),
            MinWidth = 16f,
        };
        var key = BoundKeyHelper.ShortKeyName(ContentKeyFunctions.OpenInventoryMenu);
        var heading = new ContainerButton
        {
            ToolTip = Loc.GetString("cf-hud-side-gear-tooltip", ("key", key)),
            Children =
            {
                Row(4,
                    _foldIcon,
                    new Label { Text = Loc.GetString("cf-hud-side-gear"), HorizontalExpand = true },
                    new Label { Text = key, StyleClasses = { "LabelSubText" } }),
            },
        };
        heading.OnPressed += _ => ToggleGear();
        return Column(2, heading, gear);
    }

    /// <summary>Folds or unfolds the worn gear, as the inventory key does.</summary>
    public void ToggleGear()
    {
        if (_inventory == null)
            return;

        _inventory.InventoryHotbar.Visible = !_inventory.InventoryHotbar.Visible;
        FollowGear();
    }

    /// <summary>The inventory key turns the stock clothing grid on and off, which is out of sight here: the gear follows it.</summary>
    private void FollowGear()
    {
        if (_gear == null || _inventory == null || _side is not { } side)
            return;

        var open = _inventory.InventoryHotbar.Visible;
        _foldIcon.Text = open ? IconOpen : IconFolded;
        Deck.MakeRoom(open || Root is { Height: < ShortScreen });
        if (_gear.Visible == open)
            return;

        _gear.Visible = open;
        var layouts = OpenLayouts();
        if (open)
            layouts.Add(side.ToString());
        else
            layouts.Remove(side.ToString());

        _config.SetCVar(CFCVars.HudGearOpen, string.Join(',', layouts));
        _config.SaveToFile();
    }

    private HashSet<string> OpenLayouts()
    {
        return _config.GetCVar(CFCVars.HudGearOpen)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet();
    }

    private Control Flow(string[] slots)
    {
        var flow = new WrapContainer { SeparationOverride = 2, CrossSeparationOverride = 2 };
        foreach (var slot in slots)
            flow.AddChild(Place(slot));

        flow.AddChild(Others(5));
        return flow;
    }

    /// <summary>The gear round the character.</summary>
    private Control Doll()
    {
        Control Side(params string[] slots)
        {
            var side = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
            foreach (var slot in slots)
                side.AddChild(Framed(slot));

            return side;
        }

        var last = Row(2, Framed("pocket1"), Framed("id"), Framed("pocket2"));
        last.HorizontalAlignment = HAlignment.Center;
        return Column(2,
            Row(2,
                Side("head", "eyes", "neck", "outerClothing", "jumpsuit"),
                Expand(_portrait),
                Side("ears", "mask", "gloves", "suitstorage", "shoes")),
            last,
            Others(4));
    }

    /// <summary>A place that keeps its room when the body has no such slot, so the others stay put.</summary>
    private Control Framed(string slot)
    {
        return new Control { MinSize = new Vector2(CFDeckLayout.Slot, CFDeckLayout.Slot), Children = { Place(slot) } };
    }

    private ItemSlotButtonContainer Place(string slot)
    {
        return Track(new ItemSlotButtonContainer { MaxColumns = 1, SlotGroup = InventoryUIController.CFOwnSlot + slot });
    }

    /// <summary>For any slot a body has that no layout knows of, such as a banner's.</summary>
    private ItemSlotButtonContainer Others(int columns)
    {
        return Track(new ItemSlotButtonContainer { MaxColumns = columns, SlotGroup = InventoryUIController.CFOtherSlots });
    }

    private ItemSlotButtonContainer Track(ItemSlotButtonContainer place)
    {
        _places.Add(place);
        return place;
    }

    private PanelContainer Section(Control content)
    {
        content.Margin = new Thickness(6, 4);
        var section = new PanelContainer { HorizontalExpand = true, Children = { content } };
        _sections.Add(section);
        AddChild(section);
        return section;
    }

    private Control CombatantOnly(Control control)
    {
        _combatantOnly.Add(control);
        return control;
    }

    private static Control Expand(Control control)
    {
        control.HorizontalExpand = true;
        return control;
    }

    private static BoxContainer Column(int separation, params Control[] children)
    {
        return Box(LayoutOrientation.Vertical, separation, children);
    }

    private static BoxContainer Row(int separation, params Control[] children)
    {
        return Box(LayoutOrientation.Horizontal, separation, children);
    }

    private static BoxContainer Box(LayoutOrientation orientation, int separation, Control[] children)
    {
        var box = new BoxContainer { Orientation = orientation, SeparationOverride = separation };
        foreach (var child in children)
            box.AddChild(child);

        return box;
    }

    private void UpdateSide()
    {
        FollowGear();
        var player = _player.LocalEntity;
        if (_portrait.Entity?.Owner != player)
            _portrait.SetEntity(player);

        _name.Text = player is { } uid && _entities.TryGetComponent(uid, out MetaDataComponent? meta) ? meta.EntityName : string.Empty;
        _summary.Text = player is { } body
                        && _entities.TryGetComponent(body, out CFCombatantComponent? combatant)
                        && _prototypes.TryIndex<CFClassPrototype>(combatant.ClassId ?? string.Empty, out var chosen)
            ? Loc.GetString("cf-hud-side-summary", ("class", Loc.GetString(chosen.Name)), ("level", combatant.Level))
            : string.Empty;
    }

    private void ApplySideTheme()
    {
        Deck.Stylesheet = CFHudPalette.OwnSheet;
        foreach (var section in _sections)
            section.PanelOverride = CFHudPalette.Frame();

        var header = CFHudPalette.Theme?.Proto.Header;
        _ribbon.PanelOverride = header == null ? CFHudPalette.Card() : CFHudPalette.Box(header);
        _name.FontColorOverride = CFHudPalette.Skin?.TitleText;
    }

    /// <summary>These groups win over the ordinary ones, so another layout must not find them still taken.</summary>
    private void ReleasePlaces()
    {
        var inventory = UserInterfaceManager.GetUIController<InventoryUIController>();
        foreach (var place in _places)
            inventory.RemoveSlotGroup(place.SlotGroup);
    }
}
