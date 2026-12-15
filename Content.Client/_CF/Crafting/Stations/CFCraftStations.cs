namespace Content.Client.CF.Crafting.Stations;

/// <summary>Which station view a bench gets, by the recipe tags it makes.</summary>
public static class CFCraftStations
{
    public static CFCraftStationView For(IEnumerable<string> recipeTags)
    {
        foreach (var tag in recipeTags)
        {
            switch (tag)
            {
                case "CFRecipeAnvil":
                    return new CFAnvilStationView();
                case "CFRecipeSewing":
                    return new CFTailorStationView();
            }
        }

        return new CFPlainStationView();
    }
}
