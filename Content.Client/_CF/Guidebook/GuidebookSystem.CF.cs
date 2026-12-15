using Content.Client.Guidebook.Components;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Guidebook;

public sealed partial class GuidebookSystem
{
    [Dependency] private IPrototypeManager _cfPrototypes = default!;

    /// <summary>
    /// The guides an item's help button names that still exist. CarpFinder deleted the stock guides, and stock
    /// items still name them: opening one of those would show a broken guidebook.
    /// </summary>
    public List<ProtoId<GuideEntryPrototype>> CFExistingGuides(GuideHelpComponent component)
    {
        return CFExistingGuides(component.Guides);
    }

    /// <inheritdoc cref="CFExistingGuides(GuideHelpComponent)"/>
    public List<ProtoId<GuideEntryPrototype>> CFExistingGuides(IEnumerable<ProtoId<GuideEntryPrototype>> named)
    {
        var guides = new List<ProtoId<GuideEntryPrototype>>();
        foreach (var guide in named)
        {
            if (_cfPrototypes.HasIndex(guide))
                guides.Add(guide);
        }

        return guides;
    }
}
