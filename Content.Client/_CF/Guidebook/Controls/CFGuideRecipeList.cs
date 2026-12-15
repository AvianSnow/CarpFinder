using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Character;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideRecipeList Category="Alchemy"/&gt;</c>: every crafting recipe of one category, with where it is
/// made, what it takes, its Craft DC, what teaches it and the feat it needs.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideRecipeList : BoxContainer, IDocumentTag
{
    // As CFWorkbenchSystem decides which crafting feat a result needs.
    private static readonly ProtoId<CFTraitPrototype> AlchemicalTrait = "Alchemical";
    private static readonly ProtoId<CFTraitPrototype> MagicalTrait = "Magical";
    private static readonly ProtoId<CFFeatPrototype> AlchemicalCrafting = "CFAlchemicalCrafting";
    private static readonly ProtoId<CFFeatPrototype> MagicalCrafting = "CFMagicalCrafting";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly List<CFGuideCard> _cards = new();
    private readonly List<(EntityPrototype Proto, CFWorkbenchComponent Bench)> _benches = new();
    private readonly List<(EntityPrototype Proto, CFFormulaComponent Formula)> _formulas = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideRecipeList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!CFGuideArgs.TryEnum<CFRecipeCategory>(args, "Category", true, _log.GetSawmill("guidebook.cf"), out var category))
            return false;

        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract)
                continue;
            if (proto.TryComp<CFWorkbenchComponent>(out var bench, _factory))
                _benches.Add((proto, bench));
            if (proto.TryComp<CFFormulaComponent>(out var formula, _factory))
                _formulas.Add((proto, formula));
        }

        foreach (var recipe in _prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>()
                     .Where(r => r.Category == category)
                     .OrderBy(r => _prototypes.TryIndex(r.Result, out var result) ? result.Name : r.ID))
        {
            Add(recipe);
        }

        control = this;
        return true;
    }

    private void Add(CFCraftingRecipePrototype recipe)
    {
        var result = _prototypes.TryIndex(recipe.Result, out var resultProto) ? resultProto : null;
        var title = result?.Name ?? recipe.Result.Id;
        if (recipe.ResultCount > 1)
            title = Loc.GetString("cf-guide-recipe-count", ("name", title), ("count", recipe.ResultCount));

        var stats = new List<string>();
        foreach (var requirement in recipe.Requirements)
        {
            var text = requirement.Title(_prototypes);
            if (!string.IsNullOrWhiteSpace(text))
                stats.Add(text);
        }

        var stations = _benches
            .Where(b => b.Bench.RecipeTags.Contains(recipe.Tag))
            .Select(b => b.Proto.Name)
            .Distinct()
            .OrderBy(name => name)
            .ToList();
        if (stations.Count > 0)
            stats.Add(Loc.GetString("cf-guide-recipe-station", ("names", string.Join(", ", stations))));

        stats.Add(Loc.GetString("cf-guide-recipe-time", ("seconds", (int) recipe.CraftTime.TotalSeconds)));

        var level = 0;
        var rarity = CFRarity.Common;
        if (result != null && result.TryComp<CFItemComponent>(out var item, _factory))
        {
            level = item.Level;
            rarity = item.Rarity;
            stats.Add(Loc.GetString("cf-guide-recipe-level", ("level", level), ("dc", CFCraftingRules.Dc(level, rarity))));
        }

        var teachers = _formulas
            .Where(f => f.Formula.Recipes.Contains(recipe.ID)
                        || f.Formula.Categories.Contains(recipe.Category)
                        && level <= f.Formula.MaxLevel
                        && rarity == CFRarity.Common)
            .Select(f => f.Proto.Name)
            .Distinct()
            .OrderBy(name => name)
            .ToList();
        if (teachers.Count > 0)
            stats.Add(Loc.GetString("cf-guide-recipe-taught", ("names", string.Join(", ", teachers))));

        if (result != null && result.TryComp<CFTraitComponent>(out var traits, _factory))
        {
            if (traits.HasTrait(AlchemicalTrait))
                stats.Add(FeatLine(AlchemicalCrafting));
            if (traits.HasTrait(MagicalTrait))
                stats.Add(FeatLine(MagicalCrafting));
        }

        var card = new CFGuideCard(title, null, stats, result?.Description ?? string.Empty);
        if (result != null)
            card.SetEntity(recipe.Result);

        card.SetIngredients(recipe.Requirements
            .OfType<CFItemRequirement>()
            .Select(r => r.ProtoId)
            .Where(id => _prototypes.HasIndex(id)));

        _cards.Add(card);
        AddChild(card);
    }

    private string FeatLine(ProtoId<CFFeatPrototype> feat)
    {
        var name = _prototypes.TryIndex(feat, out var proto) ? Loc.GetString(proto.Name) : feat.Id;
        return Loc.GetString("cf-guide-recipe-feat", ("name", name));
    }
}
