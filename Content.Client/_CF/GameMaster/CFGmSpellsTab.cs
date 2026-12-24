using System.Linq;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// The GM panel's Spells tab: what each casting entry of the chosen character knows and has prepared, and a search
/// over every spell with a Grant button. The server decides how a granted spell is learned.
/// </summary>
public sealed partial class CFGmSpellsTab : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const int MaxResults = 40;

    public event Action<string>? OnGrant;

    private readonly BoxContainer _known;
    private readonly BoxContainer _results;
    private readonly LineEdit _search;

    public CFGmSpellsTab()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Margin = new Thickness(4);

        _known = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        _results = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        _search = new LineEdit { PlaceHolder = Loc.GetString("cf-gm-spell-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ => RefreshResults();

        AddChild(new Label { Text = Loc.GetString("cf-gm-spells-known"), StyleClasses = { "LabelHeading" } });
        AddChild(_known);
        AddChild(new Label { Text = Loc.GetString("cf-gm-spells-grant"), StyleClasses = { "LabelHeading" } });
        AddChild(new Label { Text = Loc.GetString("cf-gm-spells-warning"), StyleClasses = { "LabelSubText" } });
        AddChild(_search);
        AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _results } });
        RefreshResults();
    }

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
            var spells = entry.Repertoire
                .Concat(entry.KnownAtRank.Select(known => known.Spell))
                .Concat(entry.PreparedSlots.Select(slot => slot.Spell))
                .Distinct()
                .Select(SpellName)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _known.AddChild(new Label
            {
                Text = Loc.GetString("cf-gm-spells-entry",
                    ("entry", CFCastingEntries.DisplayName(_prototypes, entry)),
                    ("spells", spells.Count == 0 ? Loc.GetString("cf-gm-spells-none") : string.Join(", ", spells))),
                ClipText = false,
            });
        }
    }

    private void RefreshResults()
    {
        _results.RemoveAllChildren();
        var search = _search.Text.Trim();
        var spells = _prototypes.EnumeratePrototypes<CFSpellPrototype>()
            .Where(spell => search.Length == 0
                            || spell.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                            || spell.ID.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(spell => spell.Rank)
            .ThenBy(spell => spell.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxResults);

        foreach (var spell in spells)
        {
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
            row.AddChild(new Label
            {
                Text = Loc.GetString("cf-gm-spell-row", ("name", spell.Name), ("rank", spell.Rank)),
                HorizontalExpand = true,
                ClipText = true,
            });
            var grant = new Button { Text = Loc.GetString("cf-gm-grant") };
            var id = spell.ID;
            grant.OnPressed += _ => OnGrant?.Invoke(id);
            row.AddChild(grant);
            _results.AddChild(row);
        }
    }

    private string SpellName(ProtoId<CFSpellPrototype> id)
    {
        return _prototypes.TryIndex(id, out var spell) ? spell.Name : id.Id;
    }
}
