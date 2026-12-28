using System.Linq;
using Content.Client.CF.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client.CF.Character;

/// <summary>Shared catalogue, inspector and selection list. Callers own the plan and its rules.</summary>
public sealed partial class CFPreparationView : BoxContainer
{
    public sealed record Entry(string Id, string Name, string Group, string Detail, Func<Control> Icon);
    public sealed record Pick(string Id, string Name, int Count, Action Remove);

    private readonly Label _title = new() { HorizontalExpand = true, StyleClasses = { "LabelHeading" } };
    private readonly Label _capacity = new();
    private readonly BoxContainer _meter = new() { SeparationOverride = 3 };
    private readonly OptionButton _categories = new();
    private readonly LineEdit _search = new() { HorizontalExpand = true, PlaceHolder = Loc.GetString("cf-prep-search") };
    private readonly BoxContainer _catalogue = Column();
    private readonly BoxContainer _inspector = Column();
    private readonly Label _book = Heading();
    private readonly Label _plan = Heading();
    private readonly RichTextLabel _hint = new() { HorizontalExpand = true };
    public readonly Button Clear = new() { Text = Loc.GetString("cf-prep-clear") };
    public readonly Button Commit = new();
    private readonly List<string> _groups = new();
    private readonly HashSet<string> _closed = new();
    private IReadOnlyList<Entry> _entries = Array.Empty<Entry>();
    private IReadOnlyList<Pick> _picks = Array.Empty<Pick>();
    private Color _accent;
    private string? _selected;
    private Func<string, bool> _canAdd = _ => false;
    public Action<string>? Add;
    public Action<string>? Drag;

    public CFPreparationView()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = VerticalExpand = true;
        SeparationOverride = 8;
        var header = new BoxContainer { SeparationOverride = 12 };
        header.AddChild(_title);
        header.AddChild(_capacity);
        header.AddChild(_meter);
        AddChild(header);

        var body = new BoxContainer { VerticalExpand = true, SeparationOverride = 12 };
        var left = Column();
        left.SizeFlagsStretchRatio = 1.2f;
        left.AddChild(_book);
        var tools = new BoxContainer { SeparationOverride = 6 };
        tools.AddChild(_categories);
        tools.AddChild(_search);
        left.AddChild(tools);
        left.AddChild(Scroll(_catalogue));
        body.AddChild(left);
        var right = new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = CFFlatBox.Bordered(Color.FromHex("#12151A"), Color.FromHex("#66563E")),
        };
        _inspector.Margin = new Thickness(10);
        right.AddChild(Scroll(_inspector));
        body.AddChild(right);
        AddChild(body);
        var footer = new BoxContainer { SeparationOverride = 8 };
        footer.AddChild(_hint);
        footer.AddChild(Clear);
        footer.AddChild(Commit);
        AddChild(footer);

        _categories.OnItemSelected += args =>
        {
            _categories.SelectId(args.Id);
            Draw();
        };
        _search.OnTextChanged += _ => Draw();
    }

    private static BoxContainer Column() => new()
    {
        Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 6,
    };

    private static ScrollContainer Scroll(Control child)
    {
        var scroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false };
        scroll.AddChild(child);
        return scroll;
    }

    private static Label Heading() => new() { FontColorOverride = Color.FromHex("#DCC18C") };

    public void Configure(string title, string book, string plan, string hint, Color accent, List<Entry> entries)
    {
        _title.Text = title;
        _book.Text = book;
        _plan.Text = plan;
        _hint.SetMessage(FormattedMessage.FromUnformatted(hint));
        _accent = accent;
        _capacity.FontColorOverride = accent;
        _entries = entries;
        _groups.Clear();
        _groups.Add(Loc.GetString("cf-prep-all"));
        _groups.AddRange(entries.Select(e => e.Group).Distinct());
        _categories.Clear();
        for (var i = 0; i < _groups.Count; i++)
            _categories.AddItem(_groups[i], i);
        _categories.SelectId(0);
        _selected = null;
        _search.Text = "";
        _closed.Clear();
    }

    public void Selection(List<Pick> picks, int limit, Func<string, bool> canAdd)
    {
        _picks = picks;
        _canAdd = canAdd;
        var used = picks.Sum(p => p.Count);
        _capacity.Text = Loc.GetString("cf-prep-capacity", ("count", used), ("limit", limit));
        _meter.RemoveAllChildren();
        for (var i = 0; i < Math.Min(limit, 24); i++)
        {
            _meter.AddChild(new PanelContainer
            {
                MinWidth = limit > 10 ? 6 : 14, SetHeight = 6, VerticalAlignment = VAlignment.Center,
                PanelOverride = CFFlatBox.Fill(i < used ? _accent : Color.FromHex("#40434A")),
            });
        }
        Clear.Disabled = Commit.Disabled = used == 0;
        Draw();
    }

    public void SetGroupOpen(string group, bool open)
    {
        if (open)
            _closed.Remove(group);
        else
            _closed.Add(group);

        Draw();
    }

    /// <summary>A fold for one group, remembered between redraws.</summary>
    private BoxContainer GroupFold(string group)
    {
        var rows = Column();
        var heading = new CollapsibleHeading(group);
        var fold = new Collapsible(heading, new CollapsibleBody { Children = { rows } })
        {
            BodyVisible = !_closed.Contains(group),
        };
        heading.OnToggled += args =>
        {
            if (args.Pressed)
                _closed.Remove(group);
            else
                _closed.Add(group);
        };
        _catalogue.AddChild(fold);
        return rows;
    }

    private void Draw()
    {
        _catalogue.RemoveAllChildren();
        _inspector.RemoveAllChildren();
        var group = _categories.SelectedId;
        var query = _search.Text.Trim();
        var shown = _entries.Where(e => (group == 0 || e.Group == _groups[group])
            && e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var current = shown.Find(e => e.Id == _selected) ?? shown.FirstOrDefault();
        _selected = current?.Id;
        var folds = new Dictionary<string, BoxContainer>();
        foreach (var entry in shown)
        {
            if (!folds.TryGetValue(entry.Group, out var rows))
                folds[entry.Group] = rows = GroupFold(entry.Group);

            var row = new BoxContainer { SeparationOverride = 6 };
            var art = new PanelContainer
            {
                MinWidth = 42, MinHeight = 42,
                PanelOverride = CFFlatBox.Bordered(Color.FromHex("#101117"), Color.FromHex("#957950"), 2),
            };
            art.AddChild(entry.Icon());
            if (Drag != null)
            {
                art.MouseFilter = MouseFilterMode.Stop;
                art.ToolTip = Loc.GetString("cf-sheet-spells-drag");
                art.OnKeyBindDown += args =>
                {
                    if (args.Function != EngineKeyFunctions.UIClick)
                        return;
                    args.Handle();
                    Drag?.Invoke(entry.Id);
                };
            }
            row.AddChild(art);
            var count = _picks.Where(p => p.Id == entry.Id).Sum(p => p.Count);
            var button = new Button
            {
                Text = entry.Name, HorizontalExpand = true, ClipText = true,
                ToolTip = entry.Detail, ToggleMode = true, Pressed = entry == current,
            };
            button.OnPressed += _ => { _selected = entry.Id; Draw(); };
            row.AddChild(button);
            row.AddChild(new Label { MinWidth = 32, Text = count == 0 ? "" : $"×{count}", FontColorOverride = _accent });
            var panel = new PanelContainer
            {
                PanelOverride = CFFlatBox.Bordered(Color.FromHex("#1E2128"),
                    entry == current ? _accent : Color.FromHex("#39393A")),
            };
            row.Margin = new Thickness(5);
            panel.AddChild(row);
            rows.AddChild(panel);
        }

        if (current == null)
            _catalogue.AddChild(new Label { Text = Loc.GetString("cf-prep-empty") });
        else
        {
            var groupLabel = Heading();
            groupLabel.Text = current.Group;
            _inspector.AddChild(groupLabel);
            _inspector.AddChild(new Label { Text = current.Name, ClipText = true, FontColorOverride = _accent, ToolTip = current.Name });
            var detail = new RichTextLabel { HorizontalExpand = true };
            detail.SetMessage(FormattedMessage.FromUnformatted(current.Detail));
            _inspector.AddChild(detail);
            var add = new Button { Text = Loc.GetString("cf-sheet-spells-add"), Disabled = !_canAdd(current.Id) };
            add.OnPressed += _ => Add?.Invoke(current.Id);
            _inspector.AddChild(add);
        }

        _inspector.AddChild(_plan);
        foreach (var pick in _picks)
        {
            var row = new BoxContainer { SeparationOverride = 6 };
            row.AddChild(new Label { Text = pick.Name, HorizontalExpand = true, ClipText = true, ToolTip = pick.Name });
            var minus = new Button { Text = "−" };
            minus.OnPressed += _ => pick.Remove();
            row.AddChild(minus);
            row.AddChild(new Label { Text = pick.Count.ToString(), FontColorOverride = _accent });
            var plus = new Button { Text = "+", Disabled = !_canAdd(pick.Id) };
            plus.OnPressed += _ => Add?.Invoke(pick.Id);
            row.AddChild(plus);
            _inspector.AddChild(row);
        }
    }
}
