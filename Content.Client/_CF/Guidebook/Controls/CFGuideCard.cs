using System.Linq;
using Content.Client.CF.Hud;
using Content.Client.Guidebook.Controls;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// One option or recipe in a guidebook list: a picture when there is one, a name, a line under it, stat lines and
/// a description. The guidebook's search shows only the cards whose text matches.
/// </summary>
public sealed partial class CFGuideCard : PanelContainer, ISearchableControl
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly BoxContainer _header;
    private readonly PanelContainer _headerPanel;
    private readonly List<string> _lines = new();

    private SpriteView? _figureView;
    private ProtoId<StartingGearPrototype>? _figureGear;

    public string Title { get; }

    /// <summary>The body a figure card draws, dressed: an ancestry's.</summary>
    public EntProtoId? Figure { get; private set; }

    /// <summary>The client-side entity the figure is drawn from, while the card has one.</summary>
    public EntityUid? FigureEntity { get; private set; }

    public string? Subtitle { get; }

    /// <summary>The stat lines, then the description.</summary>
    public IReadOnlyList<string> Lines => _lines;

    public CFGuideCard(string title, string? subtitle, IEnumerable<string> stats, string description)
    {
        IoCManager.InjectDependencies(this);
        Title = title;
        Subtitle = string.IsNullOrWhiteSpace(subtitle) ? null : subtitle;
        HorizontalExpand = true;
        Margin = new Thickness(4, 4, 4, 4);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        AddChild(body);

        _header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _headerPanel = new PanelContainer { HorizontalExpand = true, Children = { _header } };
        body.AddChild(_headerPanel);

        var names = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(6, 4, 6, 4),
        };
        var titleLabel = new RichTextLabel();
        titleLabel.SetMessage(FormattedMessage.FromMarkupPermissive($"[bold]{FormattedMessage.EscapeText(title)}[/bold]"));
        names.AddChild(titleLabel);
        if (Subtitle != null)
            names.AddChild(new Label { Text = Subtitle, FontColorOverride = Color.LightGray });
        _header.AddChild(names);

        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8, 4, 8, 6),
        };
        body.AddChild(text);

        foreach (var stat in stats)
        {
            if (string.IsNullOrWhiteSpace(stat))
                continue;

            _lines.Add(stat);
            text.AddChild(Text(stat));
        }

        if (!string.IsNullOrWhiteSpace(description))
        {
            _lines.Add(description);
            var label = Text(description);
            label.Margin = new Thickness(0, _lines.Count > 1 ? 4 : 0, 0, 0);
            text.AddChild(label);
        }

        ApplyTheme();
    }

    /// <summary>Draws the entity's sprite left of the name.</summary>
    public void SetEntity(EntProtoId proto)
    {
        var view = new EntityPrototypeView
        {
            Scale = new System.Numerics.Vector2(2, 2),
            Margin = new Thickness(4, 0, 0, 0),
        };
        view.SetPrototype(proto);
        _header.AddChild(view);
        view.SetPositionFirst();
    }

    /// <summary>
    /// Draws a body left of the name, wearing <paramref name="gear"/>. The body is a client-side entity that lives
    /// as long as the card is on screen.
    /// </summary>
    public void SetFigure(EntProtoId body, ProtoId<StartingGearPrototype>? gear)
    {
        Figure = body;
        _figureGear = gear;
        _figureView = new SpriteView
        {
            Scale = new System.Numerics.Vector2(2, 2),
            OverrideDirection = Direction.South,
            Margin = new Thickness(4, 0, 0, 0),
        };
        _header.AddChild(_figureView);
        _figureView.SetPositionFirst();

        // A card a page builds is not on screen yet. It spawns its figure as it enters the tree, as
        // EntityPrototypeView does, so a card that never shows never leaves a body behind.
        if (IsInsideTree)
            SpawnFigure();
    }

    /// <summary>Deletes the figure's entity. It comes back if the card is shown again.</summary>
    public void DeleteFigure()
    {
        if (FigureEntity is { } figure)
            _entities.QueueDeleteEntity(figure);

        FigureEntity = null;
        _figureView?.SetEntity(null);
    }

    private void SpawnFigure()
    {
        if (Figure is not { } body || FigureEntity != null || _figureView == null)
            return;

        var figure = _entities.Spawn(body, MapCoordinates.Nullspace);
        if (_figureGear != null)
            _systems.GetEntitySystem<StationSpawningSystem>().EquipStartingGear(figure, _figureGear, raiseEvent: false);

        FigureEntity = figure;
        _figureView.SetEntity(figure);
    }

    /// <summary>A row of small sprites under the name: a recipe's ingredients.</summary>
    public void SetIngredients(IEnumerable<EntProtoId> protos)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(8, 2, 8, 0) };
        foreach (var proto in protos)
        {
            var view = new EntityPrototypeView { Scale = new System.Numerics.Vector2(1, 1) };
            view.SetPrototype(proto);
            row.AddChild(view);
        }

        if (row.ChildCount == 0)
            return;

        var body = (BoxContainer) GetChild(0);
        body.AddChild(row);
        row.SetPositionInParent(1);
    }

    /// <summary>Draws an icon left of the name.</summary>
    public void SetIcon(SpriteSpecifier icon)
    {
        var rect = new TextureRect
        {
            Texture = _systems.GetEntitySystem<SpriteSystem>().Frame0(icon),
            TextureScale = new System.Numerics.Vector2(2, 2),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        _header.AddChild(rect);
        rect.SetPositionFirst();
    }

    public bool CheckMatchesSearch(string query)
    {
        return Title.Contains(query, StringComparison.OrdinalIgnoreCase)
               || Subtitle?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
               || _lines.Any(line => line.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    public void SetHiddenState(bool state, string query)
    {
        Visible = CheckMatchesSearch(query) ? state : !state;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        CFHudPalette.Changed += ApplyTheme;
        ApplyTheme();
        SpawnFigure();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        CFHudPalette.Changed -= ApplyTheme;
        DeleteFigure();
    }

    private void ApplyTheme()
    {
        var card = CFHudPalette.WindowCard();
        // It lies on the guidebook's own background.
        card.BackgroundColor = card.BackgroundColor.WithAlpha(CFHudPalette.InnerOpacity);
        PanelOverride = card;
        _headerPanel.PanelOverride = new StyleBoxFlat { BackgroundColor = CFHudPalette.WindowStrip };
    }

    private static RichTextLabel Text(string text)
    {
        var label = new RichTextLabel();
        label.SetMessage(FormattedMessage.FromUnformatted(text));
        return label;
    }
}
