namespace Content.Client.CF.Guidebook;

/// <summary>
/// Reads the arguments of a CarpFinder guidebook tag. A value that matches nothing fails the tag, so a misspelt
/// page fails <c>GuideEntryPrototypeTests</c> rather than showing an empty list.
/// </summary>
public static class CFGuideArgs
{
    public static bool TryEnum<T>(Dictionary<string, string> args, string key, bool required, ISawmill log, out T? value)
        where T : struct, Enum
    {
        value = null;
        if (!args.TryGetValue(key, out var text))
        {
            if (required)
                log.Error($"Guidebook tag is missing its {key} argument");
            return !required;
        }

        if (!Enum.TryParse<T>(text, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed))
        {
            log.Error($"Guidebook tag argument {key}=\"{text}\" is not a {typeof(T).Name}");
            return false;
        }

        value = parsed;
        return true;
    }
}
