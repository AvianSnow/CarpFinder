using System.Text;

namespace Content.Server.CF.DiscordRelay;

/// <summary>How a line of game chat is written for Discord. No game state, so it can be tested as plain text.</summary>
public static class CFDiscordRelayFormat
{
    /// <summary>The most characters Discord takes in one message.</summary>
    public const int MaxLength = 2000;

    // Everything Discord reads as a mention, a link or formatting.
    private const string Special = "\\*_~`|@<>#/[]()";

    /// <summary>One line: the speaker's name in brackets, then what was said.</summary>
    public static string Line(string name, string message)
    {
        return $"[{Escape(name)}] {Escape(message)}";
    }

    /// <summary>Text that Discord shows as written: no pings, links or formatting, and on one line.</summary>
    public static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 8);

        foreach (var c in text)
        {
            if (c == '\n' || c == '\r')
            {
                builder.Append(' ');
                continue;
            }

            if (Special.Contains(c))
                builder.Append('\\');

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Takes lines off the front of <paramref name="lines"/> until one more would not fit in a message, and joins them.
    /// A single line that is too long is cut.
    /// </summary>
    public static string TakeMessage(List<string> lines)
    {
        var builder = new StringBuilder();
        var taken = 0;

        foreach (var line in lines)
        {
            var extra = taken == 0 ? line.Length : line.Length + 1;
            if (builder.Length + extra > MaxLength)
                break;

            if (taken > 0)
                builder.Append('\n');

            builder.Append(line);
            taken++;
        }

        if (taken == 0 && lines.Count > 0)
        {
            builder.Append(lines[0], 0, MaxLength);
            taken = 1;
        }

        lines.RemoveRange(0, taken);
        return builder.ToString();
    }
}
