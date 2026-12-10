using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CF.Preferences;

/// <summary>
/// The first character of a new account: a random premade hero, so a new player can ready up at once instead of
/// starting in the builder with a character that has no class. The player can still make or change characters.
/// </summary>
public static class CFNewAccountProfile
{
    /// <summary>A random premade hero as a profile, or null when no hero exists.</summary>
    public static HumanoidCharacterProfile? Create(
        IPrototypeManager prototypes,
        MarkingManager markings,
        IRobustRandom random)
    {
        var heroes = CFPremadeHeroes.All(prototypes);
        if (heroes.Count == 0)
            return null;

        return CFPremadeHeroes.CreateProfile(prototypes, markings, random.Pick(heroes));
    }
}
