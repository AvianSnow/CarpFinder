using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Guidebook.Richtext;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Guidebook.Controls;

/// <summary>
/// <c>&lt;CFGuideDeityList/&gt;</c>: a card for every god of our pantheon.
/// </summary>
[UsedImplicitly]
public sealed partial class CFGuideDeityList : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<CFGuideCard> _cards = new();

    public IReadOnlyList<CFGuideCard> Cards => _cards;

    public CFGuideDeityList()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        foreach (var deity in _prototypes.EnumeratePrototypes<CFDeityPrototype>().OrderBy(d => Loc.GetString(d.Name)))
            Add(deity);

        control = this;
        return true;
    }

    private void Add(CFDeityPrototype deity)
    {
        var stats = new List<string>();

        var font = deity.DivineFont
            .Select(id => _prototypes.TryIndex(id, out var spell) ? spell.Name : id.Id)
            .ToList();
        if (font.Count > 0)
            stats.Add(Loc.GetString("cf-guide-deity-font", ("names", string.Join(", ", font))));

        var skills = deity.TrainedSkills
            .Select(id => _prototypes.TryIndex(id, out var skill) ? Loc.GetString(skill.Name) : id.Id)
            .ToList();
        if (skills.Count > 0)
            stats.Add(Loc.GetString("cf-guide-skills", ("names", string.Join(", ", skills))));

        var weapons = deity.Grants
            .OfType<CFGrantWeaponFamiliarity>()
            .Where(g => g.Favored)
            .SelectMany(g => g.Weapons)
            .Select(id => _prototypes.TryIndex(id, out var weapon) ? weapon.Name : id.Id)
            .ToList();
        if (weapons.Count > 0)
            stats.Add(Loc.GetString("cf-guide-deity-weapon", ("names", string.Join(", ", weapons))));

        var domains = deity.Domains
            .Select(id => _prototypes.TryIndex(id, out var domain) ? Loc.GetString(domain.Name) : id.Id)
            .ToList();
        if (domains.Count > 0)
            stats.Add(Loc.GetString("cf-guide-deity-domains", ("names", string.Join(", ", domains))));

        var card = new CFGuideCard(Loc.GetString(deity.Name), null, stats, Loc.GetString(deity.Description));
        _cards.Add(card);
        AddChild(card);
    }
}
