using Content.Client.CF.Stylesheets;
using System.Globalization;
using Content.Shared.CF.MonsterGear;
using Content.Shared.CF.Traits;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Crafting;

/// <summary>
/// The workbench's Refine tab: the weapons and armor on the bench down the left, and the chosen one's level, what the
/// next level gives, its powers, and what the parts beside it could do.
/// </summary>
public sealed partial class CFGearTab : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const float RowHeight = 28;
    private static Color Quiet => CFInk.On("#a0a0a0");

    /// <summary>An item, a job, and for imbuing the power and what a bane is against.</summary>
    public event Action<NetEntity, CFGearJob, ProtoId<CFImbuedPowerPrototype>?, ProtoId<CFTraitPrototype>?>? OnJob;

    private readonly BoxContainer _items = new() { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
    private readonly BoxContainer _details = new() { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 4 };
    private CFWorkbenchGearState? _state;
    private NetEntity? _selected;

    public CFGearTab()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Horizontal;
        AddChild(new ScrollContainer { SetWidth = 200, HScrollEnabled = false, Margin = new Thickness(0, 0, 8, 0), Children = { _items } });
        AddChild(new ScrollContainer { HorizontalExpand = true, HScrollEnabled = false, Children = { _details } });
    }

    public void UpdateState(CFWorkbenchGearState state)
    {
        _state = state;
        Rebuild();
    }

    private void Rebuild()
    {
        _items.RemoveAllChildren();
        _details.RemoveAllChildren();
        if (_state is not { } state)
            return;

        if (state.Items.Count == 0)
        {
            _selected = null;
            AddText("cf-gear-empty");
            return;
        }

        var index = state.Items.FindIndex(e => e.Item == _selected);
        var chosen = state.Items[Math.Max(0, index)];
        _selected = chosen.Item;
        foreach (var entry in state.Items)
        {
            var item = entry.Item;
            var button = new Button
            {
                Text = NameOf(item),
                ToggleMode = true,
                Pressed = item == _selected,
                ClipText = true,
                SetHeight = RowHeight,
                HorizontalExpand = true,
            };
            button.OnPressed += _ =>
            {
                _selected = item;
                Rebuild();
            };
            _items.AddChild(button);
        }

        Show(chosen, state);
    }

    private void Show(CFWorkbenchGearEntry entry, CFWorkbenchGearState state)
    {
        _details.AddChild(new Label { Text = NameOf(entry.Item), StyleClasses = { "LabelHeading" }, ClipText = true });
        if (entry.Blocked is { } why)
        {
            AddText(why);
            return;
        }

        var level = CFMonsterGearRules.LevelOf(entry.Copper);
        ShowLevel(entry.Copper);
        if (CFMonsterGearRules.NextGain(entry.Kind, level) is > 0 and var next)
        {
            AddLine(Loc.GetString("cf-gear-next", ("level", next),
                ("gain", Loc.GetString($"cf-gear-gain-{entry.Kind.ToString().ToLowerInvariant()}-{next}"))));
        }

        if (level < CFMonsterGearRules.MaxLevel && level >= state.LevelCap)
            AddLine(Loc.GetString("cf-gear-cap", ("level", state.LevelCap)));

        if (!state.Trained)
            AddText("cf-gear-untrained");

        AddJob(entry.Gain > 0 ? Loc.GetString("cf-gear-refine", ("worth", Gold(entry.Gain))) : Loc.GetString("cf-gear-refine-none"),
            entry.Gain > 0, entry.Item, CFGearJob.Refine);

        ShowPowers(entry, level);

        if (entry.Copper > 0)
            AddSalvage(entry.Item);
    }

    private void ShowPowers(CFWorkbenchGearEntry entry, int level)
    {
        var slots = CFMonsterGearRules.Slots(entry.Kind, level);
        if (slots == 0)
            return;

        var system = _entities.System<CFMonsterGearSystem>();
        _details.AddChild(new Label
        {
            Text = Loc.GetString("cf-gear-powers", ("count", entry.Powers.Count), ("slots", slots)),
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, 8, 0, 0),
        });

        foreach (var power in entry.Powers)
        {
            if (!_prototypes.TryIndex(power.Power, out var proto))
                continue;

            var at = CFMonsterGearRules.LevelOf(power.Copper);
            AddLine(Loc.GetString("cf-gear-power-row", ("power", system.PowerName(proto, power.Against)), ("level", at)), Color.White);
            ShowLevel(power.Copper);
            if (system.Describe(proto, power.Against, at) is { } does)
                AddLine(does);

            if (proto.NextTier(at) is { } tier)
            {
                AddLine(Loc.GetString("cf-gear-next", ("level", tier.Level),
                    ("gain", (system.Describe(proto, power.Against, tier.Level) ?? string.Empty).TrimEnd('.'))));
            }
        }

        if (entry.Offers.Count == 0)
            AddText("cf-gear-no-offer");

        foreach (var offer in entry.Offers)
        {
            if (!_prototypes.TryIndex(offer.Power, out var proto))
                continue;

            AddJob(Loc.GetString("cf-gear-imbue", ("power", system.PowerName(proto, offer.Against)), ("worth", Gold(offer.Gain))),
                true, entry.Item, CFGearJob.Imbue, offer.Power, offer.Against,
                system.Describe(proto, offer.Against, proto.NextTier(0)?.Level ?? 1));
        }
    }

    private void ShowLevel(int copper)
    {
        var level = CFMonsterGearRules.LevelOf(copper);
        if (level >= CFMonsterGearRules.MaxLevel)
        {
            AddText("cf-gear-done");
            return;
        }

        var need = CFMonsterGearRules.Cost(level + 1);
        AddLine(Loc.GetString("cf-gear-level", ("level", level)) + ". "
                + Loc.GetString("cf-gear-progress", ("have", Gold(copper)), ("need", Gold(need)), ("next", level + 1)));
        var from = CFMonsterGearRules.Cost(level);
        _details.AddChild(new ProgressBar { MinValue = from, MaxValue = need, Value = copper, SetHeight = 10 });
    }

    private void AddJob(
        string text,
        bool enabled,
        NetEntity item,
        CFGearJob job,
        ProtoId<CFImbuedPowerPrototype>? power = null,
        ProtoId<CFTraitPrototype>? against = null,
        string? tip = null)
    {
        var button = new Button { Text = text, Disabled = !enabled, ClipText = true, SetHeight = RowHeight, HorizontalExpand = true, ToolTip = tip };
        button.OnPressed += _ => OnJob?.Invoke(item, job, power, against);
        _details.AddChild(button);
    }

    /// <summary>Taking an item apart loses half of it, so the button asks once more.</summary>
    private void AddSalvage(NetEntity item)
    {
        var button = new Button
        {
            Text = Loc.GetString("cf-gear-salvage"),
            SetHeight = RowHeight,
            HorizontalExpand = true,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var asked = false;
        button.OnPressed += _ =>
        {
            if (asked)
            {
                OnJob?.Invoke(item, CFGearJob.Salvage, null, null);
                return;
            }

            asked = true;
            button.Text = Loc.GetString("cf-gear-salvage-confirm");
        };
        _details.AddChild(button);
    }

    private void AddText(string key)
    {
        AddLine(Loc.GetString(key));
    }

    private void AddLine(string text, Color? color = null)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text, defaultColor: color ?? Quiet);
        _details.AddChild(label);
    }

    private string NameOf(NetEntity net)
    {
        return _entities.TryGetEntity(net, out var item) && _entities.TryGetComponent(item, out MetaDataComponent? meta)
            ? meta.EntityName
            : "?";
    }

    private static string Gold(int copper)
    {
        return (copper / 100f).ToString("0.##", CultureInfo.InvariantCulture);
    }
}
