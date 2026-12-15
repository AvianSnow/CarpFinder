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
/// <c>&lt;CFGuideBackgroundList/&gt;</c>: a card for every background. There are hundreds, so the page turns the
/// guidebook's search on (<c>filterEnabled</c>) and each card answers it.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideBackgroundList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideBackgroundList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        foreach (var background in _prototypes.EnumeratePrototypes<CFBackgroundPrototype>()
                     .OrderBy(b => Loc.GetString(b.Name)))
        {
            Add(background);
        }

        control = this;
        return true;
    }

    private void Add(CFBackgroundPrototype background)
    {
        var stats = new List<string>
        {
            CFOptionText.Stat("cf-character-builder-stat-boosts", CFOptionText.FormatBoosts(background.AbilityBoosts)),
            Loc.GetString("cf-guide-skills",
                ("names", CFOptionText.FormatSkills(_prototypes, background.SkillBoosts, background.TrainedSkills))),
        };

        var feats = background.SkillFeats
            .Select(id => _prototypes.TryIndex(id, out var feat) ? Loc.GetString(feat.Name) : id.Id)
            .ToList();
        if (feats.Count > 0)
            stats.Add(Loc.GetString("cf-guide-skill-feats", ("names", string.Join(", ", feats))));

        var card = new CFGuideCard(
            Loc.GetString(background.Name),
            Loc.GetString($"cf-guide-rarity-{background.Rarity.ToString().ToLowerInvariant()}"),
            stats,
            Loc.GetString(background.Description));
        _cards.Add(card);
        AddChild(card);
    }
}
