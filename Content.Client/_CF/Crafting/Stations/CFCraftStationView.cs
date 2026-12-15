using Content.Shared.CF.Crafting;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Crafting.Stations;

/// <summary>
/// The middle of the workbench window: a picture of the bench. Each material the chosen recipe needs is a slot,
/// full when it lies on the bench and dimmed when it does not; the result sits where the station makes it.
/// A station view only says where each slot goes.
/// </summary>
public abstract class CFCraftStationView : Control
{
    private readonly List<CFCraftSlot> _slots = new();

    public IReadOnlyList<CFCraftSlot> Slots => _slots;

    /// <summary>The bench's own sprite.</summary>
    protected abstract SpriteView BenchView { get; }

    protected abstract EntityPrototypeView ResultView { get; }

    protected abstract ProgressBar Progress { get; }

    /// <summary>Where material slots go once the station's own places are full.</summary>
    protected abstract BoxContainer Overflow { get; }

    /// <summary>Where the material at <paramref name="index"/> goes, or null when the station has no place left.</summary>
    protected abstract Control? SlotHome(int index);

    public void Show(EntityUid? bench, CFCraftingRecipePrototype? recipe, IReadOnlyList<bool> met)
    {
        foreach (var slot in _slots)
        {
            slot.Orphan();
        }

        _slots.Clear();
        BenchView.SetEntity(bench);
        ResultView.SetPrototype(recipe?.Result);
        SetProgress(null);
        if (recipe == null)
            return;

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        for (var i = 0; i < recipe.Requirements.Count; i++)
        {
            var requirement = recipe.Requirements[i];
            var slot = new CFCraftSlot(
                requirement.IconEntity(prototypes),
                requirement.Count,
                requirement.Title(prototypes),
                missing: i >= met.Count || !met[i]);

            (SlotHome(i) ?? Overflow).AddChild(slot);
            _slots.Add(slot);
        }
    }

    /// <summary>How far the craft running at this bench has got, from 0 to 1, or null when none is.</summary>
    public void SetProgress(float? fraction)
    {
        Progress.Visible = fraction != null;
        Progress.Value = fraction ?? 0;
    }
}
