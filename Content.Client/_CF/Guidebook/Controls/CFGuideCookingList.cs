using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Cooking;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideCookingList FoodType="Soup"/&gt;</c>: every dish of one kind and what it takes. Nobody picks a
/// recipe: the cookware makes the hardest one its contents fit.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideCookingList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideCookingList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!CFGuideArgs.TryEnum<CFFoodType>(args, "FoodType", true, _log.GetSawmill("guidebook.cf"), out var type))
            return false;

        foreach (var recipe in _prototypes.EnumeratePrototypes<CFCookingRecipePrototype>()
                     .Where(r => r.FoodType == type)
                     .OrderByDescending(r => r.Complexity())
                     .ThenBy(r => DishName(r)))
        {
            Add(recipe);
        }

        control = this;
        return true;
    }

    private static string DishName(CFCookingRecipePrototype recipe)
    {
        return recipe.FoodData.Name is { } name ? Loc.GetString(name) : Loc.GetString("cf-guide-cooking-unnamed");
    }

    private void Add(CFCookingRecipePrototype recipe)
    {
        var stats = new List<string>();
        foreach (var requirement in recipe.Requirements)
        {
            var text = requirement.Title(_prototypes);
            if (!string.IsNullOrWhiteSpace(text))
                stats.Add(text);
        }

        if (stats.Count == 0)
            stats.Add(Loc.GetString("cf-guide-cooking-fallback"));

        stats.Add(Loc.GetString("cf-guide-cooking-time", ("seconds", (int) recipe.CookingTime.TotalSeconds)));

        var description = recipe.FoodData.Desc is { } desc ? Loc.GetString(desc) : string.Empty;
        var card = new CFGuideCard(
            DishName(recipe),
            Loc.GetString($"cf-guide-cookware-{recipe.FoodType.ToString().ToLowerInvariant()}"),
            stats,
            description);
        _cards.Add(card);
        AddChild(card);
    }
}
