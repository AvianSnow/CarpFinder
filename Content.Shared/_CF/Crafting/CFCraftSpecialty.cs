using Content.Shared.CF.Character;

namespace Content.Shared.CF.Crafting;

/// <summary>What Specialty Crafting can be picked for. Each has a <c>cf-pick-*</c> name in the locale.</summary>
public enum CFCraftSpecialty : byte
{
    Blacksmithing,
    Glassmaking,
    Leatherworking,
    Stonemasonry,
    Tailoring,
    Woodworking,
}

public static class CFCraftSpecialties
{
    private const string Sewing = "CFRecipeSewing";
    private const string LeatherBench = "CFRecipeLeatherWorking";

    /// <summary>+1 circumstance to Craft goods of the specialty, +2 for a master of Crafting.</summary>
    public static int Bonus(CFCraftSpecialty? specialty, CFCraftingRecipePrototype recipe, CFProficiencyRank rank)
    {
        if (specialty == null || Of(recipe) != specialty)
            return 0;

        return rank >= CFProficiencyRank.Master ? 2 : 1;
    }

    /// <summary>
    /// The specialty a recipe belongs to, or null. Sewing and leather benches decide by themselves. Elsewhere it is the
    /// material the recipe takes most of, so an axe is smith's work although its haft is wood.
    /// </summary>
    public static CFCraftSpecialty? Of(CFCraftingRecipePrototype recipe)
    {
        if (recipe.Tag == Sewing)
            return CFCraftSpecialty.Tailoring;
        if (recipe.Tag == LeatherBench)
            return CFCraftSpecialty.Leatherworking;

        CFCraftSpecialty? best = null;
        var most = 0;
        foreach (var requirement in recipe.Requirements)
        {
            if (requirement is not CFStackRequirement stack || stack.Count <= most || OfMaterial(stack.Stack.Id) is not { } kind)
                continue;

            best = kind;
            most = stack.Count;
        }

        return best;
    }

    private static CFCraftSpecialty? OfMaterial(string stack)
    {
        if (stack.EndsWith("Bar"))
            return CFCraftSpecialty.Blacksmithing;
        if (stack.EndsWith("WoodenPlanks"))
            return CFCraftSpecialty.Woodworking;
        if (stack.EndsWith("Stone"))
            return CFCraftSpecialty.Stonemasonry;
        if (stack.EndsWith("Leather"))
            return CFCraftSpecialty.Leatherworking;
        if (stack.EndsWith("GlassSheet"))
            return CFCraftSpecialty.Glassmaking;
        return stack.EndsWith("Cloth") ? CFCraftSpecialty.Tailoring : null;
    }
}
