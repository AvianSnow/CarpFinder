using System.Diagnostics.CodeAnalysis;
using Content.Client.Paper.UI;
using Content.Shared.CF.Paper;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client.CF.Paper;

/// <summary>
/// <c>[check]</c> on paper: a box the reader clicks to cycle empty, ticked and crossed. The idea is Starlight's
/// <c>CheckTagHandler</c> (CC-BY-SA-3.0 / MIT, Starlight); here the click only tells the server which box it was
/// (<see cref="CFPaperCheckMessage"/>), never the paper's text.
/// </summary>
public sealed class CFCheckTag : IMarkupTagHandler
{
    public string Name => "check";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        var state = node.Value.StringValue ?? string.Empty;
        var box = new CFCheckBox
        {
            Text = CFCheckGlyphs.For(state),
            StyleClasses = { "ButtonSquare" },
            Margin = new Thickness(1, 0, 3, 0),
            ToolTip = Loc.GetString("cf-paper-check-tooltip"),
        };

        box.OnPressed += _ =>
        {
            Control? parent = box.Parent;
            while (parent != null && parent is not PaperWindow)
            {
                parent = parent.Parent;
            }

            if (parent is PaperWindow window)
                window.CFCheck(CFCheckBox.IndexOf(box));
        };

        control = box;
        return true;
    }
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
        };
        return true;
    }
}

/// <summary>A clickable box, told apart from other buttons on the paper so they can be counted in order.</summary>
public sealed class CFCheckBox : Button
{
    /// <summary>How many clickable boxes come before this one on the page, which is the box's index in the text.</summary>
    public static int IndexOf(CFCheckBox box)
    {
        Control root = box;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        var count = 0;
        return Count(root, box, ref count) ? count : -1;
    }

    private static bool Count(Control control, CFCheckBox target, ref int count)
    {
        if (control == target)
            return true;

        if (control is CFCheckBox)
            count++;

        foreach (var child in control.Children)
        {
            if (Count(child, target, ref count))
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
