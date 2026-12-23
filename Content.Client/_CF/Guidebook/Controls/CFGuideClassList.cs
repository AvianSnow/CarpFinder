using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.CF.Character;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Character;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideClassList Book="Core"/&gt;</c>: a card for every class of one book.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideClassList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideClassList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!CFGuideArgs.TryEnum<CFClassBook>(args, "Book", true, _log.GetSawmill("guidebook.cf"), out var book))
            return false;

        foreach (var cls in _prototypes.EnumeratePrototypes<CFClassPrototype>()
                     .Where(c => c.Book == book)
                     .OrderBy(c => Loc.GetString(c.Name)))
        {
            Add(cls);
        }

        control = this;
        return true;
    }

    private void Add(CFClassPrototype cls)
    {
        var stats = new List<string>
        {
            Loc.GetString("cf-guide-key-attribute", ("name", CFOptionText.ClassKeyAbilities(_prototypes, cls))),
            Loc.GetString("cf-guide-class-hp", ("value", cls.HitPoints)),
            CFOptionText.DescribeProficiencies(cls.Proficiencies),
        };

        var slots = _prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
            .Where(c => !c.Abstract && c.Class == cls.ID)
            .Select(c => Loc.GetString(c.Slot))
            .Distinct()
            .OrderBy(name => name)
            .ToList();
        if (slots.Count > 0)
            stats.Add(Loc.GetString("cf-guide-class-choices", ("names", string.Join(", ", slots))));
        if (cls.UsesDeity)
            stats.Add(Loc.GetString("cf-guide-class-deity"));

        var card = new CFGuideCard(
            Loc.GetString(cls.Name),
            Loc.GetString($"cf-guide-rarity-{cls.Rarity.ToString().ToLowerInvariant()}"),
            stats,
            CFOptionText.DescribeClass(cls));
        _cards.Add(card);
        AddChild(card);
    }
}
