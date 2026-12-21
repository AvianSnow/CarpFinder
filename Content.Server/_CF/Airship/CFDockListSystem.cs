using Content.Server.CF.Adventure;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;

namespace Content.Server.CF.Airship;

/// <summary>
/// A helm only learns of the docks there are when stock sends it a new list: on docking, undocking and FTL. A dock
/// built or spawned in a running round was therefore missing from every helm's docking view until one of those
/// happened. This sends the list again when a dock appears. A dock anchored or unanchored later is a marked line in
/// stock's DockingSystem, which owns that subscription.
/// </summary>
public sealed partial class CFDockListSystem : EntitySystem
{
    [Dependency] private ShuttleConsoleSystem _consoles = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<DockingComponent> ent, ref MapInitEvent args)
    {
        _consoles.RefreshShuttleConsoles();
    }
}
