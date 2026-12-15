using System.Text.RegularExpressions;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Paper;

/// <summary>
/// Boxes on paper. <c>[check]</c> is one a reader clicks to cycle empty, ticked (<c>[check=done]</c>) and crossed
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
