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
/// <c>&lt;CFGuideHeritageList Ancestry="Dwarf"/&gt;</c>: a card for every heritage, one ancestry's, or with
/// <c>Ancestry="Versatile"</c> those any ancestry can take.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideHeritageList : BoxContainer, IDocumentTag
{
    public const string Versatile = "Versatile";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideHeritageList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        args.TryGetValue("Ancestry", out var ancestry);
        if (ancestry != null && ancestry != Versatile && !_prototypes.HasIndex<CFAncestryPrototype>(ancestry))
        {
            _log.GetSawmill("guidebook.cf").Error($"CFGuideHeritageList: no ancestry {ancestry}");
            return false;
        }

        var heritages = _prototypes.EnumeratePrototypes<CFHeritagePrototype>()
            .Where(h => ancestry == null
                        || ancestry == Versatile && h.Ancestries.Count == 0
                        || h.Ancestries.Contains(ancestry))
            .OrderBy(h => Loc.GetString(h.Name));

        foreach (var heritage in heritages)
            Add(heritage);

        control = this;
        return true;
    }

    private void Add(CFHeritagePrototype heritage)
    {
        var owners = heritage.Ancestries.Count == 0
            ? Loc.GetString("cf-guide-versatile")
            : string.Join(", ", heritage.Ancestries.Select(id =>
                _prototypes.TryIndex(id, out var a) ? Loc.GetString(a.Name) : id.Id));

        var stats = new List<string>();
        if (heritage.HitPoints > 0)
            stats.Add(CFOptionText.Stat("cf-character-builder-stat-hp", heritage.HitPoints.ToString()));
        if (heritage.Speed > 0)
            stats.Add(CFOptionText.Stat("cf-character-builder-stat-speed", CFOptionText.Feet(heritage.Speed)));
        if (heritage.Size is { } size)
            stats.Add(CFOptionText.Stat("cf-character-builder-stat-size", CFOptionText.SizeName(size)));
        if (heritage.Darkvision)
            stats.Add(Loc.GetString("cf-guide-darkvision"));

        var card = new CFGuideCard(Loc.GetString(heritage.Name), owners, stats, Loc.GetString(heritage.Description));
        _cards.Add(card);
        AddChild(card);
    }
}
