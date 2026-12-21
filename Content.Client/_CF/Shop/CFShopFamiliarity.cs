using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Shop;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Shop;

/// <summary>For display only. Familiarity changes weapon proficiency, never whether an item can be bought.</summary>
public sealed class CFShopFamiliarity
{
    private readonly HashSet<string> _weapons = new();
    private readonly HashSet<string> _traits = new();

    public bool Matches(CFShopListing listing)
    {
        return listing.Category == CFShopCategory.Weapon
            && (_weapons.Contains(listing.Icon ?? listing.Id) || listing.Traits.Any(_traits.Contains));
    }

    /// <summary>Once in the round the combatant has all the actual grants, including level ups.</summary>
    public static CFShopFamiliarity ForCharacter(CFCombatantComponent combat)
    {
        var result = new CFShopFamiliarity();
        foreach (var weapon in combat.FamiliarWeapons)
            result._weapons.Add(weapon.Id);
        foreach (var trait in combat.FamiliarWeaponTraits)
            result._traits.Add(trait.Id);
        return result;
    }

    /// <summary>In the starting shop the character has not spawned. Preview the chosen feats and deity.</summary>
    public static CFShopFamiliarity ForBuild(IPrototypeManager prototypes, CFCharacterBuildData build, string? ancestry)
    {
        var result = new CFShopFamiliarity();
        void Add(IEnumerable<CFGrant> grants)
        {
            foreach (var grant in grants.OfType<CFGrantWeaponFamiliarity>())
            {
                foreach (var weapon in grant.Weapons)
                    result._weapons.Add(weapon.Id);
                foreach (var trait in grant.Traits)
                    result._traits.Add(trait.Id);
            }
        }

        if (CFClassChoices.SelectedDeity(prototypes, build) is { } deity)
            Add(deity.Grants);
        foreach (var feat in CFSkills.SelectedFeats(prototypes, build, ancestry, build.Class?.Id, build.Level))
            Add(feat.Grants);

        return result;
    }
}
