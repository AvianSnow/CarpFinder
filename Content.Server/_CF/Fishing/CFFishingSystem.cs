using Content.Shared.CF.Terrain;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Fishing;

/// <summary>
/// Casual rod fishing inspired by RMC-14's bait, timed bite and measured catches.
/// The rod stays in the fisher's hand. Only the server creates the float and awards the catch.
/// </summary>
public sealed partial class CFFishingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private CFWaterSystem _water = default!;

    [SubscribeLocalEvent]
    private void OnCast(Entity<CFFishingRodComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.User, ent.Owner) || !_mobs.IsAlive(args.User))
            return;

        args.Handled = true;
        if (ent.Comp.Fisher != null)
        {
            Reel(ent, args.User);
            return;
        }

        if (_turf.GetTileRef(args.ClickLocation) is not { } tile
            || !TryComp(tile.GridUid, out MapGridComponent? grid)
            || !_water.OpenWater(tile.GridUid, grid, tile.GridIndices))
        {
            Tell(args.User, "cf-fishing-water");
            return;
        }

        var spot = _map.GridTileToLocal(tile.GridUid, grid, tile.GridIndices);
        if (!_interaction.InRangeUnobstructed(args.User, spot, ent.Comp.Range))
        {
            Tell(args.User, "cf-fishing-water");
            return;
        }

        var wait = _random.NextFloat(ent.Comp.WaitMin, ent.Comp.WaitMax);
        ent.Comp.Float = SpawnAttachedTo("CFFishingFloat", spot);
        ent.Comp.Fisher = args.User;
        ent.Comp.BiteAt = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Baited ? wait / 2 : wait);
        ent.Comp.NextCheck = _timing.CurTime;
        ent.Comp.Baited = false;
        Tell(args.User, "cf-fishing-cast");
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<CFFishingRodComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Fisher == null)
            Tell(args.User, "cf-fishing-water");
        else
            Reel(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnBait(Entity<CFFishingRodComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Fisher != null || !_hands.IsHolding(args.User, args.Used)
            || TerminatingOrDeleted(args.Used) || MetaData(args.Used).EntityPrototype is not { } bait
            || !ent.Comp.Bait.Contains(bait.ID))
            return;

        args.Handled = true;
        if (!ent.Comp.Baited)
        {
            QueueDel(args.Used);
            ent.Comp.Baited = true;
        }
        Tell(args.User, "cf-fishing-baited");
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var rods = EntityQueryEnumerator<CFFishingRodComponent>();
        while (rods.MoveNext(out var uid, out var rod))
        {
            if (rod.Fisher is not { } user)
                continue;

            // Check drifting out of range periodically, and always at a bite, timeout or reel.
            if (now < rod.NextCheck && now < (rod.EscapeAt ?? rod.BiteAt))
                continue;

            rod.NextCheck = now + TimeSpan.FromMilliseconds(200);
            if (!Valid((uid, rod), user))
            {
                Clear(rod);
                continue;
            }

            if (rod.EscapeAt is { } deadline)
            {
                if (now >= deadline)
                {
                    Clear(rod);
                    Tell(user, "cf-fishing-escaped");
                }
            }
            else if (now >= rod.BiteAt)
            {
                rod.EscapeAt = now + TimeSpan.FromSeconds(rod.BiteWindow);
                _popup.PopupEntity(Loc.GetString("cf-fishing-bite"), user, user, PopupType.Large);
            }
        }
    }

    private bool Valid(Entity<CFFishingRodComponent> ent, EntityUid user)
    {
        if (TerminatingOrDeleted(user) || !_hands.IsHolding(user, ent.Owner) || !_mobs.IsAlive(user)
            || ent.Comp.Float is not { } bobber || TerminatingOrDeleted(bobber))
            return false;

        var coords = Transform(bobber).Coordinates;
        return _turf.GetTileRef(coords) is { } tile && TryComp(tile.GridUid, out MapGridComponent? grid)
            && _water.OpenWater(tile.GridUid, grid, tile.GridIndices)
            && _interaction.InRangeUnobstructed(user, coords, ent.Comp.Range);
    }

    private void Reel(Entity<CFFishingRodComponent> ent, EntityUid user)
    {
        if (ent.Comp.Fisher != user)
            return;

        var hooked = ent.Comp.EscapeAt is { } deadline && _timing.CurTime < deadline && Valid(ent, user);
        Clear(ent.Comp);
        if (!hooked || ent.Comp.Fish.Count == 0)
        {
            Tell(user, "cf-fishing-empty");
            return;
        }

        var fish = SpawnAtPosition(_random.Pick(ent.Comp.Fish), Transform(user).Coordinates);
        _hands.TryPickupAnyHand(user, fish, animate: false);
        _popup.PopupEntity(Loc.GetString("cf-fishing-catch", ("fish", fish),
            ("length", Comp<CFCaughtFishComponent>(fish).Length)), user, user, PopupType.Medium);
    }

    private void Tell(EntityUid user, LocId message) => _popup.PopupEntity(Loc.GetString(message), user, user);

    private void Clear(CFFishingRodComponent rod)
    {
        if (rod.Float is { } bobber && !TerminatingOrDeleted(bobber))
            QueueDel(bobber);
        rod.Float = null;
        rod.Fisher = null;
        rod.EscapeAt = null;
    }

    [SubscribeLocalEvent]
    private void OnPutAway(Entity<CFFishingRodComponent> ent, ref GotUnequippedHandEvent args) => Clear(ent.Comp);

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFFishingRodComponent> ent, ref ComponentShutdown args) => Clear(ent.Comp);

    [SubscribeLocalEvent]
    private void OnExamineRod(Entity<CFFishingRodComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Baited)
            args.PushMarkup(Loc.GetString("cf-fishing-baited"));
    }

    [SubscribeLocalEvent]
    private void OnFishCreated(Entity<CFCaughtFishComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Length <= 0)
            ent.Comp.Length = _random.Next(ent.Comp.MinLength, ent.Comp.MaxLength + 1);
    }

    [SubscribeLocalEvent]
    private void OnExamineFish(Entity<CFCaughtFishComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-fishing-length", ("length", ent.Comp.Length)));
    }
}
