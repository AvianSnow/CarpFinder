using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.CF.Character;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Character;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideAncestryList Rarity="Common"/&gt;</c>: a card for every ancestry, or every ancestry of one rarity.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideAncestryList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ILogManager _log = default!;

    /// <summary>What every character starts in, so the figures are dressed.</summary>
    private static readonly ProtoId<StartingGearPrototype> Clothes = "CFGuideFigureClothes";

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideAncestryList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!CFGuideArgs.TryEnum<CFRarity>(args, "Rarity", false, _log.GetSawmill("guidebook.cf"), out var rarity))
            return false;

        var ancestries = _prototypes.EnumeratePrototypes<CFAncestryPrototype>()
            .Where(a => rarity == null || a.Rarity == rarity)
            .OrderBy(a => Loc.GetString(a.Name));

        foreach (var ancestry in ancestries)
            Add(ancestry);

        control = this;
        return true;
    }

    /// <summary>
    /// The body that shows the ancestry best: its first sprite that needs no heritage (the kobold's own sheet, the
    /// lizardfolk's reptilian body), or its own species when it has no other.
    /// </summary>
    public static ProtoId<SpeciesPrototype> GuideSpecies(CFAncestryPrototype ancestry)
    {
        foreach (var sprite in ancestry.Sprites)
        {
            if (sprite.Heritage == null)
                return sprite.Species;
        }

        return ancestry.Species;
    }

    private void Add(CFAncestryPrototype ancestry)
    {
        var heritages = _prototypes.EnumeratePrototypes<CFHeritagePrototype>()
            .Where(h => h.Ancestries.Contains(ancestry.ID))
            .Select(h => Loc.GetString(h.Name))
            .OrderBy(name => name)
            .ToList();

        var stats = new List<string>
        {
            CFOptionText.Stat("cf-character-builder-stat-hp", ancestry.HitPoints.ToString()),
            CFOptionText.Stat("cf-character-builder-stat-size", CFOptionText.SizeName(ancestry.Size)),
            CFOptionText.Stat("cf-character-builder-stat-speed", CFOptionText.Feet(ancestry.Speed)),
            CFOptionText.Stat("cf-character-builder-stat-boosts", CFOptionText.FormatBoosts(ancestry.AbilityBoosts)),
            CFOptionText.Stat("cf-character-builder-stat-flaws", CFOptionText.FormatAbilities(ancestry.AbilityFlaws)),
            CFOptionText.Stat("cf-character-builder-stat-languages", CFOptionText.JoinLanguages(_prototypes, ancestry.Languages)),
        };
        if (ancestry.Darkvision)
            stats.Add(Loc.GetString("cf-guide-darkvision"));
        if (heritages.Count > 0)
            stats.Add(Loc.GetString("cf-guide-heritages", ("names", string.Join(", ", heritages))));

        var card = new CFGuideCard(
            Loc.GetString(ancestry.Name),
            Loc.GetString($"cf-guide-rarity-{ancestry.Rarity.ToString().ToLowerInvariant()}"),
            stats,
            Loc.GetString(ancestry.Description));

        if (_prototypes.TryIndex(GuideSpecies(ancestry), out SpeciesPrototype? species)
            && _prototypes.HasIndex<EntityPrototype>(species.DollPrototype))
        {
            card.SetFigure(species.DollPrototype, Clothes);
        }

        _cards.Add(card);
        AddChild(card);
    }
}
