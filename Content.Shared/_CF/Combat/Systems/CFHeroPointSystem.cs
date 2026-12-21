using Content.Shared.Alert;
using Content.Shared.CF.Checks;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CF.Combat;

/// <summary>Players can opt into a single automatic reroll without pausing a real-time encounter.</summary>
public sealed partial class CFHeroPointSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public const int Maximum = 3;
    public static readonly ProtoId<AlertCategoryPrototype> Category = "CFHeroPoints";

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFHeroPointsComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsServer)
            Refresh(ent, ent.Comp);
    }

    public void Award(EntityUid uid)
    {
        if (!_net.IsServer || !TryComp(uid, out CFHeroPointsComponent? points) || points.Points >= Maximum)
            return;

        points.Points++;
        Refresh(uid, points);
        _popup.PopupEntity(Loc.GetString("cf-hero-point-gain", ("count", points.Points)), uid, uid);
    }

    private static ProtoId<AlertPrototype> Alert(CFHeroPointsComponent points)
        => points.Reroll ? $"CFHeroReady{points.Points}" : $"CFHeroPoint{points.Points}";

    private void Refresh(EntityUid uid, CFHeroPointsComponent points)
    {
        if (!HasComp<AlertsComponent>(uid))
            return;

        if (points.Points > 0)
            _alerts.ShowAlert(uid, Alert(points));
        else
            _alerts.ClearAlertCategory(uid, Category);
    }

    [SubscribeLocalEvent]
    private void OnClick(Entity<AlertsComponent> ent, ref CFHeroPointAlertEvent args)
    {
        if (args.Handled || !_net.IsServer || !TryComp(ent, out CFHeroPointsComponent? points)
            || points.Points <= 0 || args.AlertId != Alert(points) || _mobs.IsDead(ent.Owner))
            return;

        if (_dying.CanStabilize(ent))
        {
            // CF wakes a stabilized character at one HP so that SS14 also leaves Critical.
            points.Points = 0;
            points.Reroll = false;
            _dying.Stabilize(ent);
        }
        else
        {
            if (!_mobs.IsAlive(ent.Owner))
                return;

            points.Reroll = !points.Reroll;
        }

        Refresh(ent, points);
        args.Handled = true;
    }

    /// <summary>Keep the new roll even if it is worse. A check can use at most one fortune effect.</summary>
    public bool TryReroll(EntityUid uid, ref int die, int modifier, int dc)
    {
        if (!_net.IsServer || !TryComp(uid, out CFHeroPointsComponent? points)
            || !points.Reroll || points.Points <= 0 || !_mobs.IsAlive(uid)
            || CFDegrees.DegreeOfSuccess(die, modifier, dc).IsSuccess())
            return false;

        var first = die;
        die = _random.Next(1, 21);
        points.Points--;
        points.Reroll = false;
        Refresh(uid, points);
        _popup.PopupEntity(Loc.GetString("cf-hero-point-reroll", ("first", first), ("second", die)), uid, uid);
        return true;
    }
}

public sealed partial class CFHeroPointAlertEvent : BaseAlertEvent;
