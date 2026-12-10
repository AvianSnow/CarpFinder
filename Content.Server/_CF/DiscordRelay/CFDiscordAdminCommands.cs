namespace Content.Server.CF.DiscordRelay;

/// <summary>How the commands admins type in Discord are read. No game state, so it can be tested as plain text.</summary>
public static class CFDiscordAdminCommands
{
    /// <summary>The longest ban a duration may ask for: ten years. Anything longer should be permanent (0).</summary>
    public const uint MaxMinutes = 60 * 24 * 3650;

    /// <summary>
    /// Reads a ban's length: a bare number is minutes, and <c>m</c>, <c>h</c> or <c>d</c> after it means minutes, hours
    /// or days. 0 is a permanent ban.
    /// </summary>
    public static bool TryParseMinutes(string text, out uint minutes)
    {
        minutes = 0;
        text = text.Trim().ToLowerInvariant();
        if (text.Length == 0)
            return false;

        uint scale = 1;
        var last = text[^1];
        if (last == 'm' || last == 'h' || last == 'd')
        {
            scale = last == 'm' ? 1u : last == 'h' ? 60u : 1440u;
            text = text[..^1];
        }

        if (!uint.TryParse(text, out var amount))
            return false;

        var total = (ulong) amount * scale;
        if (total > MaxMinutes)
            return false;

        minutes = (uint) total;
        return true;
    }

    /// <summary>The words from <paramref name="from"/> on, joined as a reason, or null when there are none.</summary>
    public static string? Reason(List<string> arguments, int from)
    {
        if (arguments.Count <= from)
            return null;

        var reason = string.Join(' ', arguments.GetRange(from, arguments.Count - from)).Trim();
        return reason.Length == 0 ? null : reason;
    }
}
