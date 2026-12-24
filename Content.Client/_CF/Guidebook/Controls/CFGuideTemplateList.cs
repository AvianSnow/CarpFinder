using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Templates;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideTemplateList/&gt;</c>: a card for every monster template a GM can put on a creature, Elite and Weak
/// first.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideTemplateList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideTemplateList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        foreach (var template in _prototypes.EnumeratePrototypes<CFMonsterTemplatePrototype>()
                     .Where(t => !t.ID.Contains("Test"))
                     .OrderBy(t => t.Adjustment == CFTemplateAdjustment.None)
                     .ThenBy(t => Loc.GetString(t.Name)))
        {
            Add(template);
        }

        control = this;
        return true;
    }

    private void Add(CFMonsterTemplatePrototype template)
    {
        var stats = new List<string>();
        if (template.AddTraits.Count > 0)
            stats.Add(Loc.GetString("cf-guide-template-traits", ("names", string.Join(", ", template.AddTraits.Select(t => t.Id)))));

        var immune = template.Resistances.Where(r => r.Immunity).Select(r => r.DamageType.Id)
            .Concat(template.ImmuneTraits.Select(t => t.Id))
            .ToList();
        if (immune.Count > 0)
            stats.Add(Loc.GetString("cf-guide-template-immune", ("names", string.Join(", ", immune))));

        var resists = template.Resistances.Where(r => !r.Immunity && !r.Weakness).Select(r => r.DamageType.Id).ToList();
        if (resists.Count > 0)
            stats.Add(Loc.GetString("cf-guide-template-resists", ("names", string.Join(", ", resists))));

        var weak = template.Resistances.Where(r => r.Weakness).Select(r => r.DamageType.Id).ToList();
        if (weak.Count > 0)
            stats.Add(Loc.GetString("cf-guide-template-weak", ("names", string.Join(", ", weak))));

        var card = new CFGuideCard(Loc.GetString(template.Name), null, stats, Loc.GetString(template.Description));
        _cards.Add(card);
        AddChild(card);
    }
}
