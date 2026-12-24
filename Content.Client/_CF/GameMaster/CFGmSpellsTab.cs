using System.Linq;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// The GM panel's Spells tab: what each casting entry of the chosen character knows and has prepared, by rank, and every
/// spell to grant, in one folding section per rank: cantrips, then rank 1, rank 2 and up. The server decides how a
/// granted spell is learned.
/// </summary>
public sealed partial class CFGmSpellsTab : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<string>? OnGrant;

    private readonly BoxContainer _known;
    private readonly BoxContainer _results;
    private readonly LineEdit _search;

    // One folding section per spell rank, cantrips first. A section's rows are only made once it is opened.
    private readonly SortedDictionary<int, Section> _sections = new();

    private sealed class Section
    {
        public required Collapsible Fold;
        public required BoxContainer Rows;
        public required List<CFSpellPrototype> Spells;
        public required string Title;
    }

    public CFGmSpellsTab()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Margin = new Thickness(4);

        _known = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        _results = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        _search = new LineEdit { PlaceHolder = Loc.GetString("cf-gm-spell-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => Search(_search.Text);

        var known = new CollapsibleHeading(Loc.GetString("cf-gm-spells-known"));
        AddChild(new Collapsible(known, new CollapsibleBody { Children = { _known } }) { BodyVisible = true });
        AddChild(new Label { Text = Loc.GetString("cf-gm-spells-grant"), StyleClasses = { "LabelHeading" } });
        AddChild(new Label { Text = Loc.GetString("cf-gm-spells-warning"), StyleClasses = { "LabelSubText" } });
        AddChild(_search);
        AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _results } });
        BuildSections();
    }

    /// <summary>The ranks there are spells of, in order.</summary>
    public List<int> Ranks => _sections.Keys.ToList();

    public string SectionTitle(int rank) => _sections.TryGetValue(rank, out var section) ? section.Title : "";

    public bool IsOpen(int rank) => _sections.TryGetValue(rank, out var section) && section.Fold.BodyVisible;

    public bool IsVisible(int rank) => _sections.TryGetValue(rank, out var section) && section.Fold.Visible;

    public int RowCount(int rank) => _sections.TryGetValue(rank, out var section) ? section.Rows.ChildCount : 0;

    public void SetOpen(int rank, bool open)
    {
        if (!_sections.TryGetValue(rank, out var section))
            return;

        section.Fold.BodyVisible = open;
        FillRows(section);
    }

    /// <summary>
    /// Shows the spells whose name holds the text. A rank with something found opens; a rank with nothing is hidden.
    /// With no text every rank is back, folded.
    /// </summary>
    public void Search(string text)
    {
        text = text.Trim();
        if (_search.Text.Trim() != text)
            _search.Text = text;

        foreach (var section in _sections.Values)
        {
            var found = text.Length > 0 && section.Spells.Exists(spell => Matches(spell, text));
            section.Fold.Visible = text.Length == 0 || found;
            section.Fold.BodyVisible = found;
            FillRows(section);
        }
    }

    public void Grant(string spell) => OnGrant?.Invoke(spell);

    public void Load(IEntityManager entities, EntityUid? uid)
    {
        _known.RemoveAllChildren();
        if (uid == null || !entities.TryGetComponent(uid.Value, out CFSpellbookComponent? book) || book.Entries.Count == 0)
        {
            _known.AddChild(new Label { Text = Loc.GetString("cf-gm-spells-none"), StyleClasses = { "LabelSubText" } });
            return;
        }

        foreach (var entry in book.Entries)
        {
            _known.AddChild(new Label { Text = CFCastingEntries.DisplayName(_prototypes, entry), StyleClasses = { "LabelKeyText" } });
            var byRank = entry.Repertoire
                .Concat(entry.KnownAtRank.Select(known => known.Spell))
                .Concat(entry.PreparedSlots.Select(slot => slot.Spell))
                .Distinct()
                .Select(id => _prototypes.TryIndex(id, out var spell) ? spell : null)
                .OfType<CFSpellPrototype>()
                .GroupBy(spell => spell.Rank)
                .OrderBy(group => group.Key)
                .ToList();

            if (byRank.Count == 0)
                _known.AddChild(new Label { Text = Loc.GetString("cf-gm-spells-none"), StyleClasses = { "LabelSubText" } });

            foreach (var group in byRank)
            {
                var names = group.Select(spell => spell.Name).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase);
                _known.AddChild(new Label
                {
                    Text = Loc.GetString("cf-gm-spells-entry", ("entry", RankName(group.Key)), ("spells", string.Join(", ", names))),
                });
            }
        }
    }

    private void BuildSections()
    {
        foreach (var group in _prototypes.EnumeratePrototypes<CFSpellPrototype>().GroupBy(spell => spell.Rank).OrderBy(g => g.Key))
        {
            var title = group.Key == 0
                ? Loc.GetString("cf-gm-spells-cantrips", ("count", group.Count()))
                : Loc.GetString("cf-gm-spells-rank", ("rank", group.Key), ("count", group.Count()));
            var heading = new CollapsibleHeading(title);
            var rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2, Margin = new Thickness(12, 2, 0, 4) };
            var fold = new Collapsible(heading, new CollapsibleBody { Children = { rows } }) { BodyVisible = false };
            var section = new Section
            {
                Fold = fold,
                Rows = rows,
                Spells = group.OrderBy(spell => spell.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                Title = title,
            };
            heading.OnToggled += _ => FillRows(section);
            _sections[group.Key] = section;
            _results.AddChild(fold);
        }
    }

    /// <summary>Lists the section's spells that fit the search, if it is open; a folded one keeps none.</summary>
    private void FillRows(Section section)
    {
        section.Rows.RemoveAllChildren();
        if (!section.Fold.BodyVisible)
            return;

        var text = _search.Text.Trim();
        foreach (var spell in section.Spells)
        {
            if (text.Length > 0 && !Matches(spell, text))
                continue;

            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
            row.AddChild(new Label { Text = spell.Name, HorizontalExpand = true, ClipText = true });
            var grant = new Button { Text = Loc.GetString("cf-gm-grant") };
            var id = spell.ID;
            grant.OnPressed += _ => Grant(id);
            row.AddChild(grant);
            section.Rows.AddChild(row);
        }
    }

    private static bool Matches(CFSpellPrototype spell, string text)
    {
        return spell.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
               || spell.ID.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private static string RankName(int rank)
    {
        return rank == 0 ? Loc.GetString("cf-gm-spells-cantrips-short") : Loc.GetString("cf-gm-spells-rank-short", ("rank", rank));
    }
}
