using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Languages;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// What a character's build is made of, under the GM panel's sheet: ancestry and heritage, background, class and its
/// options, class features and feats up to the character's level, spells by rank and languages. Each is a folding
/// section, and each feat or feature in it folds open to its own text. It is drawn from the build the panel's state
/// carries, so it works for a character out of view.
/// </summary>
public sealed partial class CFGmBuildView : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<(string Title, Collapsible Fold, List<string> Entries)> _sections = new();

    public CFGmBuildView()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
    }

    public List<string> SectionTitles => _sections.Select(section => section.Title).ToList();

    public bool AllFolded => _sections.All(section => !section.Fold.BodyVisible);

    public List<string> Entries(string sectionTitle)
    {
        return _sections.FirstOrDefault(section => section.Title.Contains(sectionTitle)).Entries ?? new List<string>();
    }

    /// <summary>Whether every entry is a fold of its own.</summary>
    public bool EntriesAreFolds { get; private set; } = true;

    public void Clear()
    {
        RemoveAllChildren();
        _sections.Clear();
    }

    public void Show(CFCharacterBuildData build, string species, int level)
    {
        Clear();
        var ancestry = CFAttributeMath.FindAncestry(_prototypes, species);
        var cls = build.Class is { } classId && _prototypes.TryIndex(classId, out CFClassPrototype? found) ? found : null;

        var origin = new List<(string, string)>();
        if (ancestry != null)
            origin.Add((Loc.GetString(ancestry.Name), Loc.GetString(ancestry.Description)));
        if (build.Heritage is { } heritageId && _prototypes.TryIndex(heritageId, out var heritage))
            origin.Add((Loc.GetString(heritage.Name), Loc.GetString(heritage.Description)));
        AddSection("cf-gm-build-ancestry", origin);

        var background = new List<(string, string)>();
        if (build.Background is { } backgroundId && _prototypes.TryIndex(backgroundId, out var bg))
            background.Add((Loc.GetString(bg.Name), Loc.GetString(bg.Description)));
        AddSection("cf-gm-build-background", background);

        var options = new List<(string, string)>();
        if (cls != null)
            options.Add((Loc.GetString(cls.Name), ""));
        foreach (var choice in CFClassChoices.Selected(_prototypes, build))
        {
            options.Add((Loc.GetString("cf-gm-build-option", ("slot", Loc.GetString(choice.Slot)), ("name", Loc.GetString(choice.Name))),
                Loc.GetString(choice.Description)));
        }
        if (CFClassChoices.SelectedDeity(_prototypes, build) is { } deity)
            options.Add((Loc.GetString("cf-gm-build-deity", ("name", Loc.GetString(deity.Name))), ""));
        AddSection("cf-gm-build-class", options);

        var features = new List<(string, string)>();
        if (cls != null)
        {
            foreach (var feature in cls.Features.Where(feature => feature.Level <= level))
                features.Add((Loc.GetString("cf-gm-build-at-level", ("level", feature.Level), ("name", feature.Name)), feature.Description));
        }
        foreach (var choice in CFClassChoices.Selected(_prototypes, build))
        {
            foreach (var feature in choice.Features.Where(feature => feature.Level <= level))
                features.Add((Loc.GetString("cf-gm-build-at-level", ("level", feature.Level), ("name", feature.Name)), feature.Description));
        }
        AddSection("cf-gm-build-features", features);

        var feats = CFSkills.SelectedFeats(_prototypes, build, ancestry?.ID, build.Class?.Id, level)
            .Distinct()
            .OrderBy(feat => feat.Level)
            .ThenBy(feat => Loc.GetString(feat.Name), StringComparer.CurrentCultureIgnoreCase)
            .Select(feat => (Loc.GetString("cf-gm-build-at-level", ("level", feat.Level), ("name", Loc.GetString(feat.Name))),
                Loc.GetString(feat.Description)))
            .ToList();
        AddSection("cf-gm-build-feats", feats);

        var spells = build.Spells
            .Where(pick => pick.HasSpell)
            .GroupBy(pick => pick.Rank)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key == 0
                    ? Loc.GetString("cf-gm-spells-cantrips-short")
                    : Loc.GetString("cf-gm-spells-rank-short", ("rank", group.Key)),
                string.Join(", ", group.Select(pick => _prototypes.TryIndex(pick.Spell, out var spell) ? spell.Name : pick.Spell.Id))))
            .ToList();
        AddSection("cf-gm-build-spells", spells);

        var languages = (ancestry?.Languages.Select(language => language.Id) ?? Enumerable.Empty<string>())
            .Concat(build.Languages.Select(language => language.Id))
            .Distinct()
            .Select(id => (_prototypes.TryIndex<CFLanguagePrototype>(id, out var language) ? Loc.GetString(language.Name) : id, ""))
            .ToList();
        AddSection("cf-gm-build-languages", languages);
    }

    private void AddSection(string title, List<(string Name, string Text)> entries)
    {
        var heading = Loc.GetString(title, ("count", entries.Count));
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2, Margin = new Thickness(12, 2, 0, 4) };
        if (entries.Count == 0)
            body.AddChild(new Label { Text = Loc.GetString("cf-gm-spells-none"), StyleClasses = { "LabelSubText" } });

        foreach (var (name, text) in entries)
        {
            var label = new RichTextLabel { Margin = new Thickness(12, 0, 0, 4) };
            label.SetMessage(FormattedMessage.FromUnformatted(text.Length > 0 ? text : Loc.GetString("cf-gm-build-no-text")));
            body.AddChild(new Collapsible(new CollapsibleHeading(name), new CollapsibleBody { Children = { label } }) { BodyVisible = false });
        }

        var fold = new Collapsible(new CollapsibleHeading(heading), new CollapsibleBody { Children = { body } }) { BodyVisible = false };
        AddChild(fold);
        _sections.Add((heading, fold, entries.Select(entry => entry.Name).ToList()));
    }
}
