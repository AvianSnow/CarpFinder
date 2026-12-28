using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// The one way a thrown flask breaks (<see cref="CFShatterComponent"/>): glass, its liquid on the floor, and the flask
/// gone. Bombs and potions both use it. Server only.
/// </summary>
public sealed partial class CFShatterSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;

    [SubscribeLocalEvent]
    private void OnLand(Entity<CFShatterComponent> flask, ref LandEvent args)
    {
        Shatter(flask, args.User);
    }

    /// <summary>Breaks it where it is, on nobody in particular, and lets its other components do what they do then.</summary>
    public void Shatter(Entity<CFShatterComponent> flask, EntityUid? user)
    {
        var coordinates = Transform(flask).Coordinates;
        if (!TryBreak(flask, coordinates, out var puddle))
            return;

        var ev = new CFShatteredEvent(user, coordinates, puddle);
        RaiseLocalEvent(flask, ref ev);
    }

    /// <summary>
    /// Only breaks it and spills it at a place. False when it already broke this tick. The flask still exists until the
    /// tick ends, so its other components can be read after this.
    /// </summary>
    public bool TryBreak(Entity<CFShatterComponent> flask, EntityCoordinates coordinates, out EntityUid? puddle)
    {
        puddle = null;
        if (!_net.IsServer || flask.Comp.Broken || TerminatingOrDeleted(flask))
            return false;

        flask.Comp.Broken = true;
        _audio.PlayPvs(flask.Comp.BreakSound, coordinates);
        if (flask.Comp.Reagent is { } reagent)
        {
            var solution = new Solution(reagent, FixedPoint2.New(flask.Comp.Units));
            if (_puddles.TrySpillAt(coordinates, solution, out var spilled, sound: false))
                puddle = spilled;
        }

        QueueDel(flask);
        return true;
    }
}
