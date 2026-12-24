using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Content.Shared.Humanoid;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// The GM panel's Edit build tab: the chosen character's ancestry, heritage, background, class and its options, as
/// drop-downs. Apply sends the edit; the server sends the character back to level 1 on it, with all its XP. Apply is
/// disabled while the edit lacks what <see cref="CFGameMasterRules.Missing"/> asks for.
/// </summary>
public sealed partial class CFGmEditTab : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The edited build and the species it is for, when Apply is pressed.</summary>
    public event Action<CFCharacterBuildData, string>? OnApply;

    public readonly Button ApplyButton;
    public readonly Label PreviewLabel;

    private readonly GridContainer _grid;
    private readonly Label _missingLabel;
    private readonly Label _emptyLabel;

    private CFCharacterBuildData? _current;
    private CFCharacterBuildData? _edit;
    private string _species = "";
    private string _oldSpecies = "";
    private string _name = "";
    private int _level;
    private int _totalXp;
    private bool _dirty;
    private bool _confirming;

    public CFGmEditTab()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Margin = new Thickness(4);

        _emptyLabel = new Label { Text = Loc.GetString("cf-gm-edit-soon"), StyleClasses = { "LabelSubText" } };
        _grid = new GridContainer { Columns = 2, HorizontalExpand = true, VSeparationOverride = 4, HSeparationOverride = 8 };
        PreviewLabel = new Label { HorizontalExpand = true };
        _missingLabel = new Label { StyleClasses = { "LabelSubText" } };
        ApplyButton = new Button { Text = Loc.GetString("cf-gm-apply"), HorizontalAlignment = HAlignment.Left };
        ApplyButton.OnPressed += _ => Apply();

        AddChild(_emptyLabel);
        AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _grid } });
        AddChild(PreviewLabel);
        AddChild(new Label { Text = Loc.GetString("cf-gm-edit-warning"), StyleClasses = { "LabelSubText" } });
        AddChild(_missingLabel);
        AddChild(ApplyButton);
        Clear();
    }

    /// <summary>The edit as it stands, or null when there is nothing to edit.</summary>
    public CFCharacterBuildData? Edited => _edit;

    /// <summary>
    /// Starts an edit from the build the server sent. While the GM has changed something, a new state with the same
    /// build only refreshes the preview: the edit in progress is kept. A different build from the server (an edit
    /// applied, a level taken) starts over from it unless the GM has unsaved changes.
    /// </summary>
    public void Load(string name, int level, int totalXp, CFCharacterBuildData build, string species)
    {
        _name = name;
        _level = level;
        _totalXp = totalXp;

        var same = _current != null && _current.Equals(build) && _oldSpecies == species;
        if (_edit != null && (same || _dirty))
        {
            Rebuild();
            if (!same)
                _missingLabel.Text = Loc.GetString("cf-gm-edit-changed-meanwhile");
            return;
        }

        _current = build.Clone();
        _edit = build.Clone();
        _oldSpecies = species;
        _species = species;
        _dirty = false;
        _confirming = false;
        Rebuild();
    }

    public void Clear()
    {
        _current = null;
        _edit = null;
        _dirty = false;
        _confirming = false;
        _grid.RemoveAllChildren();
        _emptyLabel.Visible = true;
        PreviewLabel.Text = "";
        _missingLabel.Text = "";
        ApplyButton.Disabled = true;
    }

    public void SetAncestry(string species)
    {
        _species = species;
        Changed();
    }

    public void SetHeritage(string? id)
    {
        if (_edit == null)
            return;

        _edit.Heritage = id;
        Changed();
    }

    public void SetBackground(string id)
    {
        if (_edit == null)
            return;

        _edit.Background = id;
        Changed();
    }

    /// <summary>A new class drops the old one's options, deity and feat, as the lobby does.</summary>
    public void SetClass(string id)
    {
        if (_edit == null || _edit.Class?.Id == id)
            return;

        _edit.Class = id;
        _edit.ClassChoices.Clear();
        _edit.Deity = null;
        _edit.ClassFeat = null;
        Changed();
    }

    public void SetClassChoice(string slot, string? id)
    {
        if (_edit == null)
            return;

        _edit.ClassChoices.RemoveAll(choice =>
            _prototypes.TryIndex(choice, out CFClassChoicePrototype? proto) && proto.Slot.Id == slot);
        if (id != null)
            _edit.ClassChoices.Add(id);
        Changed();
    }

    public void SetDeity(string? id)
    {
        if (_edit == null)
            return;

        _edit.Deity = id;
        Changed();
    }

    public void SetClassFeat(string? id)
    {
        if (_edit == null)
            return;

        _edit.ClassFeat = id;
        Changed();
    }

    /// <summary>The first click asks, naming what the character loses; the second sends the edit.</summary>
    public void Apply()
    {
        if (_edit == null || ApplyButton.Disabled)
            return;

        if (!_confirming)
        {
            _confirming = true;
            ApplyButton.Text = Loc.GetString("cf-gm-apply-confirm", ("levels", CFGameMasterRules.LevelsToRetake(_level)));
            return;
        }

        _confirming = false;
        _dirty = false;
        ApplyButton.Text = Loc.GetString("cf-gm-apply");
        OnApply?.Invoke(_edit.Clone(), _species);
    }

    private void Changed()
    {
        _dirty = true;
        _confirming = false;
        ApplyButton.Text = Loc.GetString("cf-gm-apply");
        Rebuild();
    }

    private void Rebuild()
    {
        if (_edit == null || _current == null)
            return;

        _emptyLabel.Visible = false;
        _grid.RemoveAllChildren();

        var ancestry = CFAttributeMath.FindAncestry(_prototypes, _species);
        AddRow("cf-gm-edit-ancestry", _prototypes.EnumeratePrototypes<CFAncestryPrototype>()
                .Select(a => (a.Species.Id, Loc.GetString(a.Name))), _species, false, id => SetAncestry(id!));

        var heritages = _prototypes.EnumeratePrototypes<CFHeritagePrototype>()
            .Where(h => h.Ancestries.Count == 0 || ancestry != null && h.Ancestries.Contains(ancestry.ID))
            .Select(h => (h.ID, Loc.GetString(h.Name)));
        AddRow("cf-gm-edit-heritage", heritages, _edit.Heritage?.Id, true, SetHeritage);

        AddRow("cf-gm-edit-background", _prototypes.EnumeratePrototypes<CFBackgroundPrototype>()
                .Select(b => (b.ID, Loc.GetString(b.Name))), _edit.Background?.Id, false, id => SetBackground(id!));

        AddRow("cf-gm-edit-class", _prototypes.EnumeratePrototypes<CFClassPrototype>()
                .Select(c => (c.ID, Loc.GetString(c.Name))), _edit.Class?.Id, false, id => SetClass(id!));

        if (_edit.Class is { } classId && _prototypes.TryIndex(classId, out CFClassPrototype? cls))
        {
            foreach (var slot in CFClassChoices.Slots(_prototypes, classId))
            {
                var options = _prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
                    .Where(c => c.Class == classId && c.Slot == slot)
                    .Select(c => (c.ID, Loc.GetString(c.Name)));
                var picked = CFClassChoices.Selected(_prototypes, _edit).FirstOrDefault(c => c.Slot == slot)?.ID;
                var slotId = slot.Id;
                AddRow(slot, options, picked, true, id => SetClassChoice(slotId, id));
            }

            if (cls.UsesDeity)
            {
                AddRow("cf-gm-edit-deity", _prototypes.EnumeratePrototypes<CFDeityPrototype>()
                        .Select(d => (d.ID, Loc.GetString(d.Name))), _edit.Deity?.Id, true, SetDeity);
            }

            AddRow("cf-gm-edit-class-feat", _prototypes.EnumeratePrototypes<CFFeatPrototype>()
                    .Where(f => f.FitsClass(classId, 1))
                    .Select(f => (f.ID, Loc.GetString(f.Name))), _edit.ClassFeat?.Id, true, SetClassFeat);
        }

        RefreshApply(ancestry);
    }

    private void RefreshApply(CFAncestryPrototype? ancestry)
    {
        var oldAncestry = CFAttributeMath.FindAncestry(_prototypes, _oldSpecies)?.ID ?? "";
        var prepared = CFGameMasterRules.PrepareEdit(_prototypes, _current!, CFGameMasterRules.Overlay(_current!, _edit!), oldAncestry, ancestry?.ID ?? "");
        var missing = CFGameMasterRules.Missing(_prototypes, _species, prepared, _current);

        var unchanged = _species == _oldSpecies && prepared.Equals(_current);
        ApplyButton.Disabled = missing.Count > 0 || unchanged;
        _missingLabel.Text = missing.Count == 0
            ? ""
            : Loc.GetString("cf-gm-edit-missing", ("missing", string.Join(" ", missing.Select(id => Loc.GetString(id)))));

        var className = prepared.Class is { } id && _prototypes.TryIndex(id, out CFClassPrototype? cls) ? Loc.GetString(cls.Name) : "";
        PreviewLabel.Text = Loc.GetString("cf-gm-edit-preview",
            ("name", _name), ("class", className), ("xp", _totalXp),
            ("retake", CFGameMasterRules.LevelsToRetake(_level)), ("top", _level));
    }

    private void AddRow(string label, IEnumerable<(string Id, string Name)> options, string? selected, bool allowNone, Action<string?> picked)
    {
        _grid.AddChild(new Label { Text = Loc.GetString(label), VerticalAlignment = VAlignment.Center });

        var ids = new List<string?>();
        var button = new OptionButton { HorizontalExpand = true, MinWidth = 260 };
        if (allowNone)
        {
            ids.Add(null);
            button.AddItem(Loc.GetString("cf-gm-edit-none"), 0);
        }

        foreach (var (id, name) in options.OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            button.AddItem(name, ids.Count);
            ids.Add(id);
        }

        var index = ids.IndexOf(selected);
        if (index >= 0)
            button.SelectId(index);

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            picked(ids[args.Id]);
        };
        _grid.AddChild(button);
    }
}
