using System.Linq;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.MonsterGear;
using Robust.Client.UserInterface;

namespace Content.Client.CF.Crafting;

public sealed class CFWorkbenchBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CFWorkbenchWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CFWorkbenchWindow>();
        _window.OnCraft += recipe => SendMessage(new CFWorkbenchCraftMessage(recipe));
        _window.OnDailyProject += recipe => SendMessage(new CFWorkbenchCraftMessage(recipe, dailyProject: true));
        _window.OnPiece += (item, slot, part) => SendMessage(new CFWorkbenchModularMessage(item, slot, part));
        _window.Gear.OnJob += (item, job, power, against) => SendMessage(new CFWorkbenchGearMessage(item, job, power, against));

        // The middle of the window is a picture of this bench, chosen by what it makes.
        var tags = EntMan.TryGetComponent(Owner, out CFWorkbenchComponent? bench)
            ? bench.RecipeTags.Select(t => t.Id)
            : Enumerable.Empty<string>();
        _window.SetStation(Owner, tags);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CFWorkbenchState workbench)
            _window?.UpdateState(workbench);
    }
}
