using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.GameMaster;

/// <summary>
/// The GM panel's Edit build tab: every level 1 pick of the chosen character, as drop-downs in folding sections:
/// Origin (ancestry, heritage, its boosts and feat), Background (its boosts and skills), Class (options, deity, feat,
/// class skills), Ability boosts, and Spells. Apply sends the edit; the server sends the character back to level 1 on it,
/// with all its XP. Apply is disabled while nothing changed or the edit lacks what
/// <see cref="CFGameMasterRules.Missing"/> asks for, and asks once more before it sends.
/// </summary>
public sealed partial class CFGmEditTab : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const string Origin = "Origin";
    private const string Background = "Background";
    private const string Class = "Class";
    private const string Boosts = "Ability boosts";
    private const string Spells = "Spells";

    private static readonly string[] SectionOrder = { Origin, Background, Class, Boosts, Spells };

    /// <summary>The edited build and the species it is for, when Apply is pressed.</summary>
    public event Action<CFCharacterBuildData, string>? OnApply;

    public readonly Button ApplyButton;
    public readonly Label PreviewLabel;

    private readonly BoxContainer _sections;
    private readonly Label _missingLabel;
    private readonly Label _emptyLabel;

    // Which sections the GM has open; kept across the rebuild every pick causes.
    private readonly Dictionary<string, bool> _open = new() { [Origin] = true };
    private readonly Dictionary<string, Collapsible> _folds = new();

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
        _sections = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 4 };
        PreviewLabel = new Label { HorizontalExpand = true };
        _missingLabel = new Label { StyleClasses = { "LabelSubText" } };
        ApplyButton = new Button { Text = Loc.GetString("cf-gm-apply"), HorizontalAlignment = HAlignment.Left };
        ApplyButton.OnPressed += _ => Apply();

        AddChild(_emptyLabel);
        AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _sections } });
        AddChild(PreviewLabel);
        AddChild(new Label { Text = Loc.GetString("cf-gm-edit-warning"), StyleClasses = { "LabelSubText" } });
        AddChild(_missingLabel);
        AddChild(ApplyButton);
        Clear();
    }

    /// <summary>The edit as it stands, or null when there is nothing to edit.</summary>
    public CFCharacterBuildData? Edited => _edit;

    public List<string> SectionTitles => SectionOrder.Where(_folds.ContainsKey).ToList();

    public bool IsOpen(string section) => _folds.TryGetValue(section, out var fold) && fold.BodyVisible;

    public void SetOpen(string section, bool open)
    {
        _open[section] = open;
        if (_folds.TryGetValue(section, out var fold))
            fold.BodyVisible = open;
    }

    /// <summary>How many class skills the edited build picks.</summary>
    public int ClassSkillSlots { get; private set; }

    /// <summary>How many spells of a rank the edited build picks at level 1.</summary>
    public int SpellSlots(int rank) => SpellRanks().FirstOrDefault(slots => slots.Rank == rank).Count;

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
        _sections.RemoveAllChildren();
        _folds.Clear();
        _emptyLabel.Visible = true;
        PreviewLabel.Text = "";
        _missingLabel.Text = "";
        ApplyButton.Disabled = true;
    }

    /// <summary>
    /// A new ancestry's default body. Picking the ancestry the character already has keeps the body it wears, which may
    /// be another of that ancestry's sprites.
    /// </summary>
    public void SetAncestry(string species)
    {
        var picked = CFAttributeMath.FindAncestry(_prototypes, species)?.ID;
        var old = CFAttributeMath.FindAncestry(_prototypes, _oldSpecies)?.ID;
        _species = picked != null && picked == old ? _oldSpecies : species;
        Changed();
    }

    public void SetHeritage(string? id) => Edit(build => build.Heritage = id);

    public void SetAncestryFeat(string? id) => Edit(build => build.AncestryFeat = id);

    public void SetAncestryBoost(int slot, CFAbility? ability) => Edit(build => SetSlot(build.AncestryFreeBoosts, slot, ability));

    public void SetBackground(string id) => Edit(build =>
    {
        build.Background = id;
        build.BackgroundBoost = null;
        build.BackgroundFreeBoost = null;
        build.BackgroundTrainedSkills.Clear();
    });

    public void SetBackgroundBoost(CFAbility? ability) => Edit(build => build.BackgroundBoost = ability);

    public void SetBackgroundFreeBoost(CFAbility? ability) => Edit(build => build.BackgroundFreeBoost = ability);

    public void SetBackgroundSkill(int slot, string? skill) =>
        Edit(build => SetSlot(build.BackgroundTrainedSkills, slot, skill == null ? (ProtoId<CFAbilitySkillPrototype>?) null : new ProtoId<CFAbilitySkillPrototype>(skill)));

    /// <summary>A new class drops the old one's options, deity and feat, as the lobby does.</summary>
    public void SetClass(string id)
    {
        if (_edit == null || _edit.Class?.Id == id)
            return;

        Edit(build =>
        {
            build.Class = id;
            build.ClassChoices.Clear();
            build.Deity = null;
            build.ClassFeat = null;
        });
    }

    public void SetClassChoice(string slot, string? id) => Edit(build =>
    {
        build.ClassChoices.RemoveAll(choice =>
            _prototypes.TryIndex(choice, out CFClassChoicePrototype? proto) && proto.Slot.Id == slot);
        if (id != null)
            build.ClassChoices.Add(id);
    });

    public void SetDeity(string? id) => Edit(build => build.Deity = id);

    public void SetClassFeat(string? id) => Edit(build => build.ClassFeat = id);

    public void SetClassSkill(int slot, string? skill) =>
        Edit(build => SetSlot(build.ClassTrainedSkills, slot, skill == null ? (ProtoId<CFAbilitySkillPrototype>?) null : new ProtoId<CFAbilitySkillPrototype>(skill)));

    public void SetFreeBoost(int slot, CFAbility? ability) => Edit(build => SetSlot(build.FreeBoosts, slot, ability));

    public void SetSpell(int rank, int index, string? spell) => Edit(build =>
    {
        build.Spells.RemoveAll(pick => pick.Rank == rank && pick.Index == index);
        if (spell != null)
            build.Spells.Add(new CFSpellPick { Rank = rank, Index = index, Spell = spell });
    });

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

    private void Edit(Action<CFCharacterBuildData> change)
    {
        if (_edit == null)
            return;

        change(_edit);
        Changed();
    }

    /// <summary>Sets the slot'th pick of a list, or takes it away with null.</summary>
    private static void SetSlot<T>(List<T> list, int slot, T? value) where T : struct
    {
        if (value is not { } picked)
        {
            if (slot < list.Count)
                list.RemoveAt(slot);
            return;
        }

        if (slot < list.Count)
            list[slot] = picked;
        else
            list.Add(picked);
    }

    private void Changed()
    {
        _dirty = true;
        _confirming = false;
        ApplyButton.Text = Loc.GetString("cf-gm-apply");
        Rebuild();
    }

    private IReadOnlyList<CFSpellRankSlots> SpellRanks()
    {
        if (_edit?.Class is not { } classId || !_prototypes.TryIndex(classId, out CFClassPrototype? cls))
            return Array.Empty<CFSpellRankSlots>();

        return CFSpellSlots.ForClass(cls, 1, _edit);
    }

    private void Rebuild()
    {
        if (_edit == null || _current == null)
            return;

        _emptyLabel.Visible = false;
        _sections.RemoveAllChildren();
        _folds.Clear();

        var ancestry = CFAttributeMath.FindAncestry(_prototypes, _species);
        var cls = _edit.Class is { } classId && _prototypes.TryIndex(classId, out CFClassPrototype? found) ? found : null;
        var abilities = Enum.GetValues<CFAbility>().Select(a => (a.ToString(), Loc.GetString($"cf-ability-{a.ToString().ToLowerInvariant()}"))).ToList();

        // Origin.
        var origin = Section(Origin);
        AddRow(origin, "cf-gm-edit-ancestry", _prototypes.EnumeratePrototypes<CFAncestryPrototype>()
                .Select(a => (a.Species.Id, Loc.GetString(a.Name))), ancestry?.Species.Id, false, id => SetAncestry(id!));
        AddRow(origin, "cf-gm-edit-heritage", _prototypes.EnumeratePrototypes<CFHeritagePrototype>()
                .Where(h => h.Ancestries.Count == 0 || ancestry != null && h.Ancestries.Contains(ancestry.ID))
                .Select(h => (h.ID, Loc.GetString(h.Name))), _edit.Heritage?.Id, true, SetHeritage);
        if (ancestry != null)
        {
            var count = CFAttributeMath.CountAncestryFreeBoosts(ancestry, _edit.AncestryFreeBoosts.Count > 0 && _edit.AlternateAncestryBoosts);
            var allowed = abilities.Where(a => CFAttributeMath.CanChooseAncestryBoost(ancestry, Enum.Parse<CFAbility>(a.Item1), _edit.AlternateAncestryBoosts)).ToList();
            for (var i = 0; i < count; i++)
            {
                var slot = i;
                AddRow(origin, Loc.GetString("cf-gm-edit-ancestry-boost", ("slot", i + 1)), allowed, Picked(_edit.AncestryFreeBoosts, i), true,
                    id => SetAncestryBoost(slot, Ability(id)));
            }

            AddRow(origin, "cf-gm-edit-ancestry-feat", _prototypes.EnumeratePrototypes<CFFeatPrototype>()
                    .Where(f => f.Fits(ancestry.ID, 1))
                    .Select(f => (f.ID, Loc.GetString(f.Name))), _edit.AncestryFeat?.Id, true, SetAncestryFeat);
        }

        // Background.
        var background = Section(Background);
        AddRow(background, "cf-gm-edit-background", _prototypes.EnumeratePrototypes<CFBackgroundPrototype>()
                .Select(b => (b.ID, Loc.GetString(b.Name))), _edit.Background?.Id, false, id => SetBackground(id!));
        if (_edit.Background is { } backgroundId && _prototypes.TryIndex(backgroundId, out var bg))
        {
            var restricted = CFAttributeMath.BackgroundBoostChoices(bg).Select(a => (a.ToString(), Loc.GetString($"cf-ability-{a.ToString().ToLowerInvariant()}")));
            AddRow(background, "cf-gm-edit-background-boost", restricted, _edit.BackgroundBoost?.ToString(), true, id => SetBackgroundBoost(Ability(id)));
            AddRow(background, "cf-gm-edit-background-free-boost", abilities, _edit.BackgroundFreeBoost?.ToString(), true, id => SetBackgroundFreeBoost(Ability(id)));

            var skills = SkillOptions();
            var backgroundSlots = CFSkills.BackgroundSkillSlots(bg).Count;
            for (var i = 0; i < backgroundSlots; i++)
            {
                var slot = i;
                AddRow(background, Loc.GetString("cf-gm-edit-background-skill", ("slot", i + 1)), skills,
                    i < _edit.BackgroundTrainedSkills.Count ? _edit.BackgroundTrainedSkills[i].Id : null, true, id => SetBackgroundSkill(slot, id));
            }
        }

        // Class.
        var classSection = Section(Class);
        AddRow(classSection, "cf-gm-edit-class", _prototypes.EnumeratePrototypes<CFClassPrototype>()
                .Select(c => (c.ID, Loc.GetString(c.Name))), _edit.Class?.Id, false, id => SetClass(id!));
        ClassSkillSlots = 0;
        if (cls != null)
        {
            foreach (var slot in CFClassChoices.Slots(_prototypes, cls.ID))
            {
                var options = _prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
                    .Where(c => c.Class == cls.ID && c.Slot == slot)
                    .Select(c => (c.ID, Loc.GetString(c.Name)));
                var picked = CFClassChoices.Selected(_prototypes, _edit).FirstOrDefault(c => c.Slot == slot)?.ID;
                var slotId = slot.Id;
                AddRow(classSection, slot, options, picked, true, id => SetClassChoice(slotId, id));
            }

            if (cls.UsesDeity)
            {
                AddRow(classSection, "cf-gm-edit-deity", _prototypes.EnumeratePrototypes<CFDeityPrototype>()
                        .Select(d => (d.ID, Loc.GetString(d.Name))), _edit.Deity?.Id, true, SetDeity);
            }

            AddRow(classSection, "cf-gm-edit-class-feat", _prototypes.EnumeratePrototypes<CFFeatPrototype>()
                    .Where(f => f.FitsClass(cls.ID, 1))
                    .Select(f => (f.ID, Loc.GetString(f.Name))), _edit.ClassFeat?.Id, true, SetClassFeat);

            var modifiers = CFAttributeMath.ComputeModifiers(_prototypes, _species, _edit);
            ClassSkillSlots = CFSkills.ClassSkillSlotCount(cls, modifiers);
            var skills = SkillOptions();
            for (var i = 0; i < ClassSkillSlots; i++)
            {
                var slot = i;
                AddRow(classSection, Loc.GetString("cf-gm-edit-class-skill", ("slot", i + 1)), skills,
                    i < _edit.ClassTrainedSkills.Count ? _edit.ClassTrainedSkills[i].Id : null, true, id => SetClassSkill(slot, id));
            }
        }

        // The four free boosts every character takes.
        var boosts = Section(Boosts);
        for (var i = 0; i < CFAttributeMath.FinishingFreeBoostCount; i++)
        {
            var slot = i;
            AddRow(boosts, Loc.GetString("cf-gm-edit-free-boost", ("slot", i + 1)), abilities, Picked(_edit.FreeBoosts, i), true,
                id => SetFreeBoost(slot, Ability(id)));
        }

        // Level 1 spells, by rank.
        var spells = Section(Spells);
        var ranks = SpellRanks();
        if (ranks.Count == 0 || CFSpellSlots.TraditionOf(_prototypes, _edit) is not { } tradition)
        {
            spells.AddChild(new Label { Text = Loc.GetString("cf-gm-edit-no-spells"), StyleClasses = { "LabelSubText" } });
            spells.AddChild(new Control());
        }
        else
        {
            foreach (var (rank, count) in ranks)
            {
                var options = _prototypes.EnumeratePrototypes<CFSpellPrototype>()
                    .Where(spell => spell.Rank == rank && spell.HasTradition(tradition))
                    .Select(spell => (spell.ID, spell.Name))
                    .ToList();
                for (var i = 0; i < count; i++)
                {
                    var index = i;
                    var picked = _edit.Spells.FirstOrDefault(pick => pick.Rank == rank && pick.Index == i)?.Spell.Id;
                    var label = rank == 0
                        ? Loc.GetString("cf-gm-edit-cantrip", ("slot", i + 1))
                        : Loc.GetString("cf-gm-edit-spell", ("rank", rank), ("slot", i + 1));
                    AddRow(spells, label, options, picked, true, id => SetSpell(rank, index, id));
                }
            }
        }

        RefreshApply(ancestry);
    }

    private List<(string, string)> SkillOptions()
    {
        return _prototypes.EnumeratePrototypes<CFAbilitySkillPrototype>()
            .Select(skill => (skill.ID, Loc.GetString(skill.Name)))
            .ToList();
    }

    private static string? Picked(List<CFAbility> list, int slot) => slot < list.Count ? list[slot].ToString() : null;

    private static CFAbility? Ability(string? id) => id != null && Enum.TryParse<CFAbility>(id, out var ability) ? ability : null;

    /// <summary>A folding section with a two-column grid for its rows. It opens as the GM last left it.</summary>
    private GridContainer Section(string title)
    {
        var grid = new GridContainer { Columns = 2, HorizontalExpand = true, VSeparationOverride = 4, HSeparationOverride = 8, Margin = new Thickness(8, 2, 0, 6) };
        var heading = new CollapsibleHeading(Loc.GetString("cf-gm-edit-section-" + title.Replace(' ', '-').ToLowerInvariant()));
        var fold = new Collapsible(heading, new CollapsibleBody { Children = { grid } }) { BodyVisible = _open.GetValueOrDefault(title) };
        heading.OnToggled += args => _open[title] = args.Pressed;
        _folds[title] = fold;
        _sections.AddChild(fold);
        return grid;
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

    private void AddRow(GridContainer grid, string label, IEnumerable<(string Id, string Name)> options, string? selected, bool allowNone, Action<string?> picked)
    {
        grid.AddChild(new Label { Text = Loc.GetString(label), VerticalAlignment = VAlignment.Center });

        var ids = new List<string?>();
        var button = new OptionButton { HorizontalExpand = true, MinWidth = 240 };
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
        grid.AddChild(button);
    }
}
