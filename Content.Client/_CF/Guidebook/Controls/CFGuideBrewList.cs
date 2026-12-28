using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Items;
using Content.Shared.Chemistry.Reaction;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary><c>&lt;CFGuideBrewList/&gt;</c>: every item a brew is bottled as, and what it is mixed from.</summary>
[UsedImplicitly]
public sealed partial class CFGuideBrewList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _factory = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideBrewList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        var brews = new List<(EntityPrototype Item, int Level, ReactionPrototype Reaction)>();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<CFBottledBrewComponent>(out var brew, _factory) || brew.Reagent.Id != proto.ID)
                continue;

            var reaction = _prototypes.EnumeratePrototypes<ReactionPrototype>()
                .FirstOrDefault(r => r.Products.ContainsKey(brew.Reagent));
            if (reaction != null)
                brews.Add((proto, proto.TryComp<CFItemComponent>(out var item, _factory) ? item.Level : 0, reaction));
        }

        foreach (var (item, level, reaction) in brews.OrderBy(b => b.Level).ThenBy(b => b.Item.Name))
        {
            var lines = reaction.Reactants
                .Select(r => Loc.GetString("cf-guide-brew-part", ("amount", r.Value.Amount), ("name", _prototypes.Index(r.Key).LocalizedName)))
                .ToList();
            lines.Add(Loc.GetString("cf-guide-brew-makes", ("amount", reaction.Products.Values.First())));
            if (reaction.MinimumTemperature > 0f)
                lines.Add(Loc.GetString("cf-guide-brew-heat"));

            var card = new CFGuideCard(item.Name, Loc.GetString("cf-guide-brew-level", ("level", level)), lines, item.Description);
            _cards.Add(card);
            AddChild(card);
        }

        control = this;
        return true;
    }
}
