using System.Linq;
using Content.Shared.CF.Shop;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Preferences;

/// <summary>Turns a <see cref="CFPremadeHeroPrototype"/> into a character the player owns.</summary>
public static class CFPremadeHeroes
{
    /// <summary>Every premade hero, in list order.</summary>
    public static List<CFPremadeHeroPrototype> All(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<CFPremadeHeroPrototype>()
            .Where(hero => hero.Listed)
            .OrderBy(hero => hero.Order)
            .ThenBy(hero => hero.CharacterName)
            .ToList();
    }

    /// <summary>
    /// A new profile for the hero: body, build, the job at High and the gear bought. The caller saves it into a free
    /// slot, which validates it as it does every profile.
    /// </summary>
    public static HumanoidCharacterProfile CreateProfile(
        IPrototypeManager prototypes,
        MarkingManager markings,
        CFPremadeHeroPrototype hero)
    {
        var markingList = hero.Markings
            .Select(marking => new Marking(marking.Id, new List<Color> { marking.Color }))
            .ToList();

        var appearance = new HumanoidCharacterAppearance(
            hero.EyeColor,
            hero.SkinColor,
            markings.ConvertMarkings(markingList, hero.Species));

        var profile = HumanoidCharacterProfile.DefaultWithSpecies(hero.Species, hero.Sex)
            .WithName(hero.CharacterName)
            .WithAge(hero.Age)
            .WithGender(hero.Gender)
            .WithCharacterAppearance(HumanoidCharacterAppearance.EnsureValid(appearance, hero.Species, hero.Sex))
            .WithJobPriorities(new[] { new KeyValuePair<ProtoId<JobPrototype>, JobPriority>(hero.Job, JobPriority.High) })
            .WithCFBuild(hero.Build);

        if (hero.FlavorText is { } flavor)
            profile = profile.WithFlavorText(Loc.GetString(flavor));

        var roleId = CFLoadouts.Role;
        if (!prototypes.TryIndex<RoleLoadoutPrototype>(roleId, out var roleProto))
            return profile;

        var role = new RoleLoadout(roleId);
        role.SetDefault(profile, null, prototypes, force: true);
        foreach (var gear in hero.Gear)
        {
            var group = roleProto.Groups.FirstOrDefault(id =>
                prototypes.TryIndex(id, out var groupProto) && groupProto.Loadouts.Contains(gear));

            if (group == default)
                continue;

            if (role.SelectedLoadouts.TryGetValue(group, out var picks) && picks.Any(pick => pick.Prototype == gear))
                continue;

            role.AddLoadout(group, gear, prototypes);
        }

        return profile.WithLoadout(role);
    }
}
