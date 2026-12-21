using System.Text.RegularExpressions;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Paper;

/// <summary>
/// Boxes, blanks, signature and date lines on paper. <c>[check]</c> is one a reader clicks to cycle empty, ticked (<c>[check=done]</c>) and crossed
/// (<c>[check=cross]</c>). <c>[tick]</c> and <c>[tick=done]</c> are boxes the game fills in, as on a quest's paper,
/// and nobody clicks. The idea is Starlight's <c>[check]</c> tag; here a click sends only which box it was, never
/// the paper's text, so reading a paper is never a way to rewrite it.
/// </summary>
public static class CFPaperChecks
{
    public const string Done = "done";
    public const string Cross = "cross";

    private static readonly Regex CheckTag = new(@"\[check(?:=(done|cross))?\]");

    /// <summary>The text with the box at <paramref name="index"/> moved on one state, or null when there is none.</summary>
    public static string? Cycle(string text, int index)
    {
        if (index < 0)
            return null;

        var match = CheckTag.Match(text);
        for (var i = 0; i < index && match.Success; i++)
        {
            match = match.NextMatch();
        }

        if (!match.Success)
            return null;

        var next = match.Groups[1].Value switch
        {
            "" => $"[check={Done}]",
            Done => $"[check={Cross}]",
            _ => "[check]",
        };

        return text[..match.Index] + next + text[(match.Index + match.Length)..];
    }

    /// <summary>The longest text a reader may write into one blank.</summary>
    public const int MaxFormLength = 120;

    /// <summary>
    /// The text with the <paramref name="index"/>th <paramref name="tag"/> (<c>[form]</c>, <c>[signature]</c>,
    /// <c>[datetime]</c>) replaced, or null when there is none.
    /// </summary>
    public static string? FillNth(string text, string tag, int index, string replacement)
    {
        if (index < 0)
            return null;

        var pos = 0;
        for (var i = 0; ; i++)
        {
            var at = text.IndexOf(tag, pos, StringComparison.Ordinal);
            if (at < 0)
                return null;

            if (i == index)
                return text[..at] + replacement + text[(at + tag.Length)..];

            pos = at + tag.Length;
        }
    }

    /// <summary>What a reader wrote into a blank, made safe to put into a paper's markup: one line, short, escaped.</summary>
    public static string? CleanForm(string? written)
    {
        if (written == null)
            return null;

        var line = written.Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (line.Length == 0)
            return null;

        if (line.Length > MaxFormLength)
            line = line[..MaxFormLength];

        return Robust.Shared.Utility.FormattedMessage.EscapeText(line);
    }

    /// <summary>Whether a paper still has a signature line nobody has signed.</summary>
    public static bool HasUnsigned(string text)
    {
        return text.Contains(SignatureTag, StringComparison.Ordinal);
    }

    public const string FormTag = "[form]";
    public const string SignatureTag = "[signature]";
    public const string DateTag = "[datetime]";

    /// <summary>A box the game fills in, ticked or empty.</summary>
    public static string Tick(bool done)
    {
        return done ? $"[tick={Done}]" : "[tick]";
    }
}

/// <summary>Client to server: the reader clicked the box at this index on the paper.</summary>
[Serializable, NetSerializable]
public sealed class CFPaperCheckMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

/// <summary>Client to server: the reader wrote this into the blank at this index.</summary>
[Serializable, NetSerializable]
public sealed class CFPaperFormMessage(int index, string text) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
    public readonly string Text = text;
}

/// <summary>Client to server: the reader signs the signature line at this index with their own name.</summary>
[Serializable, NetSerializable]
public sealed class CFPaperSignMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

/// <summary>Client to server: the reader writes today's date and the hour into the date line at this index.</summary>
[Serializable, NetSerializable]
public sealed class CFPaperDateMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}
