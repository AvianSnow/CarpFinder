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
/// <remarks>
/// Not abstract: each station's XAML has this class as its root element, and XamlIL then emits a
/// <c>new CFCraftStationView()</c>, which the client sandbox refuses for an abstract class.
/// </remarks>
[Virtual]
public class CFCraftStationView : Control
{
    private readonly List<CFCraftSlot> _slots = new();

    private SpriteView? _benchView;
    private EntityPrototypeView? _resultView;
    private ProgressBar? _progress;
    private BoxContainer? _overflow;

    public IReadOnlyList<CFCraftSlot> Slots => _slots;

    /// <summary>
    /// Called by each station after loading its XAML: the bench's own sprite, where the result goes,
    /// the progress bar, and where material slots go once the station's own places are full.
    /// </summary>
    protected void SetParts(SpriteView bench, EntityPrototypeView result, ProgressBar progress, BoxContainer overflow)
    {
        _benchView = bench;
        _resultView = result;
        _progress = progress;
        _overflow = overflow;
    }

    /// <summary>Where the material at <paramref name="index"/> goes, or null for the overflow row.</summary>
    protected virtual Control? SlotHome(int index) => null;

    public void Show(EntityUid? bench, CFCraftingRecipePrototype? recipe, IReadOnlyList<bool> met)
    {
        foreach (var slot in _slots)
        {
            slot.Orphan();
        }

        _slots.Clear();
        _benchView?.SetEntity(bench);
        _resultView?.SetPrototype(recipe?.Result);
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

            (SlotHome(i) ?? _overflow ?? (Control) this).AddChild(slot);
            _slots.Add(slot);
        }
    }

    /// <summary>How far the craft running at this bench has got, from 0 to 1, or null when none is.</summary>
    public void SetProgress(float? fraction)
    {
        if (_progress == null)
            return;

        _progress.Visible = fraction != null;
        _progress.Value = fraction ?? 0;
    }
}
