using System.Diagnostics.CodeAnalysis;
using Content.Client.Paper.UI;
using Content.Shared.CF.Paper;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client.CF.Paper;

/// <summary>
/// Paperwork tags, after Starlight's (<c>CheckTagHandler</c>, <c>FormTagHandler</c>, <c>SignatureTagHandler</c>,
/// <c>DateTimeTagHandler</c>, Starlight). Each draws a small button on the paper; a click tells the server only which
/// tag it was (<see cref="CFPaperCheckMessage"/> and the rest), never the paper's text.
/// </summary>
public abstract class CFPaperButtonTag : IMarkupTagHandler
{
    public abstract string Name { get; }

    protected abstract string Text(MarkupNode node);

    protected abstract string Tooltip { get; }

    private static readonly Color Ink = Color.FromHex("#33241a");

    private static StyleBoxFlat Box()
    {
        var box = new StyleBoxFlat(Color.FromHex("#33241a18")) { BorderColor = Ink.WithAlpha(0.6f), BorderThickness = new Thickness(1) };
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 1);
        return box;
    }

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        var button = new CFPaperTagButton(Name)
        {
            Text = Text(node),
            StyleClasses = { "ButtonSquare" },
            Margin = new Thickness(1, 0, 3, 0),
            ToolTip = Loc.GetString(Tooltip),
            // On a sheet, not in a window: a thin box in ink, whatever the UI theme's buttons look like.
            StyleBoxOverride = Box(),
            ModulateSelfOverride = Color.White,
        };
        button.Label.FontColorOverride = Ink;

        button.OnPressed += _ =>
        {
            Control? parent = button.Parent;
            while (parent != null && parent is not PaperWindow)
            {
                parent = parent.Parent;
            }

            if (parent is PaperWindow window)
                window.CFTagPressed(Name, button.Index(), button);
        };

        control = button;
        return true;
    }
}

/// <summary><c>[check]</c>: a box the reader clicks to cycle empty, ticked and crossed.</summary>
public sealed class CFCheckTag : CFPaperButtonTag
{
    public override string Name => "check";
    protected override string Tooltip => "cf-paper-check-tooltip";
    protected override string Text(MarkupNode node) => CFCheckGlyphs.For(node.Value.StringValue ?? string.Empty);
}

/// <summary><c>[form]</c>: a blank the reader writes a line into.</summary>
public sealed class CFFormTag : CFPaperButtonTag
{
    public override string Name => "form";
    protected override string Tooltip => "cf-paper-form-tooltip";
    protected override string Text(MarkupNode node) => Loc.GetString("cf-paper-form-button");
}

/// <summary><c>[signature]</c>: a line the reader signs with their character's name.</summary>
public sealed class CFSignatureTag : CFPaperButtonTag
{
    public override string Name => "signature";
    protected override string Tooltip => "cf-paper-sign-tooltip";
    protected override string Text(MarkupNode node) => Loc.GetString("cf-paper-sign-button");
}

/// <summary><c>[datetime]</c>: a line the reader dates with the world clock's day and hour.</summary>
public sealed class CFDateTag : CFPaperButtonTag
{
    public override string Name => "datetime";
    protected override string Tooltip => "cf-paper-date-tooltip";
    protected override string Text(MarkupNode node) => Loc.GetString("cf-paper-date-button");
}

/// <summary><c>[tick]</c> and <c>[tick=done]</c>: a box the game fills in, as on a quest's paper. Nobody clicks it.</summary>
public sealed class CFTickTag : IMarkupTagHandler
{
    public string Name => "tick";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = new Label
        {
            Text = CFCheckGlyphs.For(node.Value.StringValue ?? string.Empty),
            Margin = new Thickness(1, 0, 3, 0),
            FontColorOverride = Color.FromHex("#33241a"), // a label is drawn light, which does not show on paper
        };
        return true;
    }
}

/// <summary>A paperwork button, told apart by its tag so the ones of a kind can be counted in order.</summary>
public sealed class CFPaperTagButton(string tag) : Button
{
    public readonly string Tag = tag;

    /// <summary>How many buttons of this tag come before this one on the page: the tag's index in the paper's text.</summary>
    public int Index()
    {
        Control root = this;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        var count = 0;
        return Count(root, ref count) ? count : -1;
    }

    private bool Count(Control control, ref int count)
    {
        if (control == this)
            return true;

        if (control is CFPaperTagButton other && other.Tag == Tag)
            count++;

        foreach (var child in control.Children)
        {
            if (Count(child, ref count))
                return true;
        }

        return false;
    }
}

public static class CFCheckGlyphs
{
    public static string For(string state)
    {
        return state switch
        {
            CFPaperChecks.Done => "☑",
            CFPaperChecks.Cross => "☒",
            _ => "☐",
        };
    }
}
