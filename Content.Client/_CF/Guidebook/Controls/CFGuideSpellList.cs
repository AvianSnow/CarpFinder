using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Character;
using Content.Shared.CF.Traits;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideSpellList Rank="1" Tradition="Arcane"/&gt;</c>: the catalog's spells of one rank, or with
/// <c>Focus="true"</c> the focus spells. A spell of a tradition is a catalog spell; one with none is a focus spell.
/// Rituals are on neither list.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideSpellList : BoxContainer, IDocumentTag
{
    public const int MaxRank = (CFExperienceComponent.MaxLevel + 1) / 2;

    private static readonly ProtoId<CFTraitPrototype> Ritual = "Ritual";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideSpellList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        var log = _log.GetSawmill("guidebook.cf");
        var hasRank = args.TryGetValue("Rank", out var rankText);
        var focus = args.TryGetValue("Focus", out var focusText) && focusText == "true";

        if (hasRank == focus)
        {
            log.Error("CFGuideSpellList takes either Rank or Focus=\"true\"");
            return false;
        }

        var rank = 0;
        if (hasRank && (!int.TryParse(rankText, out rank) || rank < 0 || rank > MaxRank))
        {
            log.Error($"CFGuideSpellList: Rank=\"{rankText}\" is not 0 to {MaxRank}");
            return false;
        }

        if (!CFGuideArgs.TryEnum<CFSpellTradition>(args, "Tradition", false, log, out var tradition))
            return false;

        var spells = _prototypes.EnumeratePrototypes<CFSpellPrototype>()
            .Where(s => !s.Traits.Contains(Ritual))
            .Where(s => focus ? s.Traditions.Count == 0 : s.Traditions.Count > 0 && s.Rank == rank)
            .Where(s => tradition == null || s.Traditions.Contains(tradition.Value))
            .OrderBy(s => s.Name);

        foreach (var spell in spells)
            Add(spell);

        control = this;
        return true;
    }

    private void Add(CFSpellPrototype spell)
    {
        var subtitle = Loc.GetString($"cf-guide-cost-{spell.ActionCost.ToString().ToLowerInvariant()}");
        if (spell.Traditions.Count > 0)
        {
            var traditions = spell.Traditions.Select(t => Loc.GetString($"cf-guide-tradition-{t.ToString().ToLowerInvariant()}"));
            subtitle += " · " + string.Join(", ", traditions);
        }

        var traits = spell.Traits
            .Select(id => _prototypes.TryIndex(id, out var trait) ? trait.Name : id.Id)
            .ToList();

        var stats = new List<string>();
        if (traits.Count > 0)
            stats.Add(Loc.GetString("cf-guide-spell-traits", ("names", string.Join(", ", traits))));
        AddStat(stats, "cf-guide-spell-range", spell.Range);
        AddStat(stats, "cf-guide-spell-area", spell.Area);
        AddStat(stats, "cf-guide-spell-targets", spell.Targets);
        AddStat(stats, "cf-guide-spell-duration", spell.Duration);
        AddStat(stats, "cf-guide-spell-defense", spell.Defense);

        var card = new CFGuideCard(spell.Name, subtitle, stats, spell.Summary);
        var action = new EntProtoId($"CF{spell.ID}");
        if (_prototypes.HasIndex(action))
            card.SetEntity(action);

        _cards.Add(card);
        AddChild(card);
    }

    private static void AddStat(List<string> stats, string loc, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            stats.Add(Loc.GetString(loc, ("value", value)));
    }
}
