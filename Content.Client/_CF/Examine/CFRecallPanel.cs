using System.Numerics;
using Content.Client.CF.Stylesheets;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Recall;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Examine;

/// <summary>
/// Recall Knowledge in the examine popup: level, AC and weakest save, then a row each of chips for what the
/// creature is weak to, resists and is immune to.
/// </summary>
public sealed class CFRecallPanel : BoxContainer
{
    private const float RowLabelWidth = 90;

    // The popup is 400 wide at most. A wrap container only wraps inside a width of its own.
    private const float ChipsWidth = 280;

    // A long label, such as "all damage except ...", wraps inside its chip.
    private const float ChipTextWidth = 250;

    private readonly IPrototypeManager _prototypes;

    public CFRecallPanel(CFRecallReport report, bool remembered, IPrototypeManager prototypes)
    {
        _prototypes = prototypes;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        Margin = new Thickness(6, 2, 6, 6);

        AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = CFInk.On("#6B5236") },
            MinSize = new Vector2(0, 1),
            Margin = new Thickness(0, 2),
        });

        var heading = Loc.GetString("cf-recall-heading");
        if (remembered)
            heading += "  ·  " + Loc.GetString("cf-recall-from-memory");

        AddChild(new Label { Text = heading, FontColorOverride = CFInk.Gold });

        if (report.Failed)
        {
            AddLine("italic", Loc.GetString("cf-act-recall-fail"));
            return;
        }

        if (report.Dubious)
            AddLine("italic", Loc.GetString("cf-act-recall-dubious"));

        foreach (var facts in report.Facts)
        {
            AddFacts(facts);
        }
    }

    private void AddFacts(CFRecallFacts facts)
    {
        var line = Loc.GetString(facts.ExactLevel ? "cf-recall-line-level" : "cf-recall-line-about", ("level", facts.Level));
        if (facts.ArmorClass is { } ac)
            line += "  ·  " + Loc.GetString("cf-recall-line-ac", ("ac", ac));

        line += "  ·  " + Loc.GetString("cf-recall-line-save", ("save", facts.WeakestSave.ToString()));
        AddLine("bold", line);

        AddRow(facts, CFRecallDefenseKind.Weakness, "cf-recall-row-weak", "#9BD16A");
        AddRow(facts, CFRecallDefenseKind.Resistance, "cf-recall-row-resist", "#F08A6A");
        AddRow(facts, CFRecallDefenseKind.Immunity, "cf-recall-row-immune", "#B9BDC9");
    }

    private void AddLine(string tag, string text)
    {
        var label = new RichTextLabel();
        label.SetMessage(FormattedMessage.FromMarkupOrThrow($"[{tag}]{FormattedMessage.EscapeText(text)}[/{tag}]"));
        AddChild(label);
    }

    private void AddRow(CFRecallFacts facts, CFRecallDefenseKind kind, string title, string hex)
    {
        var tone = CFInk.On(hex);
        WrapContainer? chips = null;
        foreach (var defense in facts.Defenses)
        {
            if (defense.Kind != kind)
                continue;

            if (chips == null)
            {
                var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
                row.AddChild(new Label
                {
                    Text = Loc.GetString(title),
                    FontColorOverride = tone,
                    MinWidth = RowLabelWidth,
                    VerticalAlignment = VAlignment.Top,
                });
                chips = new WrapContainer { SetWidth = ChipsWidth, SeparationOverride = 4, CrossSeparationOverride = 4 };
                row.AddChild(chips);
                AddChild(row);
            }

            chips.AddChild(Chip(defense, tone));
        }
    }

    private Control Chip(CFRecallDefense defense, Color tone)
    {
        var text = defense.Amount > 0
            ? Loc.GetString("cf-recall-amount", ("type", defense.Label), ("amount", defense.Amount))
            : defense.Label;
        // Not a span: the client sandbox rejects one.
        if (text.Length > 0)
            text = text.Substring(0, 1).ToUpperInvariant() + text.Substring(1);

        var inside = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4 };
        if (defense.DamageType != null && _prototypes.TryIndex<CFDamageTypePrototype>(defense.DamageType, out var type))
        {
            inside.AddChild(new PanelContainer
            {
                PanelOverride = new StyleBoxFlat { BackgroundColor = type.Color },
                SetSize = new Vector2(7, 7),
                VerticalAlignment = VAlignment.Center,
            });
        }

        var words = new RichTextLabel { MaxWidth = ChipTextWidth };
        var message = new FormattedMessage();
        message.AddText(text);
        words.SetMessage(message, tone);
        inside.AddChild(words);

        var chip = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = tone.WithAlpha(0.16f),
                BorderColor = tone.WithAlpha(0.85f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 6,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 1,
                ContentMarginBottomOverride = 1,
            },
        };
        chip.AddChild(inside);
        return chip;
    }
}
