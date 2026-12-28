using Content.Shared.Audio;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Cooking;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.CF.Alchemy;

/// <summary>Brewing in a <see cref="CFCauldronComponent"/> on a fire. Anyone can: no formula, feat or roll.</summary>
public sealed partial class CFCauldronSystem : EntitySystem
{
    [Dependency] private CFRefiningSystem _refining = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFCauldronComponent>();
        while (query.MoveNext(out var uid, out var cauldron))
        {
            if (!cauldron.Bubbling || now <= cauldron.LastHeatingTime + cauldron.BubblesFor)
                continue;

            cauldron.Bubbling = false;
            _ambient.SetAmbience(uid, false);
        }
    }

    /// <summary>A mug or mortar is poured and an empty vial filled, not put in.</summary>
    [SubscribeLocalEvent]
    private void OnStorageInteractAttempt(Entity<CFCauldronComponent> ent, ref StorageInteractUsingAttemptEvent args)
    {
        if (HasComp<SolutionTransferComponent>(args.Used) || HasComp<InjectorComponent>(args.Used) || HasComp<CFEmptyVialComponent>(args.Used))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFCauldronComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Bubbling)
            args.PushMarkup(Loc.GetString("cf-brew-examine-bubbling"));
        else if (NextToBoilDown(ent) != null)
            args.PushMarkup(Loc.GetString("cf-brew-examine-cold"));
    }

    /// <summary>Each second on a fire.</summary>
    [SubscribeLocalEvent]
    private void OnHeated(Entity<CFCauldronComponent> ent, ref CFHeatedEvent args)
    {
        ent.Comp.LastHeatingTime = _timing.CurTime;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.SolutionId, out var soln, out var solution))
            return;

        var next = NextToBoilDown(ent);
        if (next == null && solution.Volume <= FixedPoint2.Zero)
            return;

        if (!ent.Comp.Bubbling)
        {
            ent.Comp.Bubbling = true;
            _ambient.SetAmbience(ent, true);
        }

        if (next is { } item)
        {
            if (_refining.TryRefine(item, soln.Value, bottles: true))
            {
                ent.Comp.Full = false;
                return;
            }

            // Too full for the next thing. What is in it still brews, which makes room.
            if (!ent.Comp.Full)
                _popup.PopupEntity(Loc.GetString("cf-brew-full"), ent);

            ent.Comp.Full = true;
        }

        if (solution.Temperature < ent.Comp.BrewTemperature)
            return;

        _solutions.SetCanReact(soln.Value, true);
        _solutions.SetCanReact(soln.Value, false);
    }

    private EntityUid? NextToBoilDown(Entity<CFCauldronComponent> ent)
    {
        if (!_containers.TryGetContainer(ent, ent.Comp.ContainerId, out var container))
            return null;

        foreach (var item in container.ContainedEntities)
        {
            if (_refining.Yields(item, bottles: true) != null)
                return item;
        }

        return null;
    }
}
