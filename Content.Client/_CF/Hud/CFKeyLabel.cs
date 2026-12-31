using System.Text;
using Content.Client.UserInterface;
using Robust.Client.Input;

namespace Content.Client.CF.Hud;

/// <summary>A key as it fits on a slot.</summary>
public static class CFKeyLabel
{
    /// <summary>
    /// The stock short name, such as 1. It is blank for a key with a modifier, so that gets its first letter: S1 for Shift
    /// with 1.
    /// </summary>
    public static string For(IInputManager input, IKeyBinding binding)
    {
        if (BoundKeyHelper.TryGetShortKeyName(binding.Function, out var name))
            return name;

        var label = new StringBuilder();
        foreach (var modifier in new[] { binding.Mod3, binding.Mod2, binding.Mod1 })
        {
            if (modifier != Keyboard.Key.Unknown)
                label.Append(modifier.ToString().Substring(0, 1));
        }

        var key = binding.BaseKey.ToString();
        return label.Append(key.StartsWith("Num") ? key.Substring(key.Length - 1) : input.GetKeyName(binding.BaseKey)).ToString();
    }
}
