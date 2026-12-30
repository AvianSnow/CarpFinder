using Content.Shared.CF.Combat;

namespace Content.Shared.CF.Afflictions;

public sealed partial class CFAfflictionSystem
{
    /// <summary>A save against each affliction of this kind now, beside the ones it asks for by itself. A failure changes nothing.</summary>
    public void Flush(EntityUid uid, CFConditionKind marker)
    {
        if (!_net.IsServer || !TryComp(uid, out CFAfflictionsComponent? comp))
            return;

        for (var i = comp.Active.Count - 1; i >= 0; i--)
        {
            var active = comp.Active[i];
            if (!_prototypes.Resolve(active.Id, out var proto) || proto.UntilCured || Marker(proto) != marker)
                continue;

            var degree = _conditions.RollDefense(uid, proto.Defense, Math.Max(active.InfusedDc, proto.Dc), out _, proto.Traits);
            var change = Math.Min(0, StageChange(active, proto, degree, 0));
            if (change == 0)
                continue;

            // The onset counts as one stage above nothing, so any success ends it there.
            if (active.Stage + change <= 0)
            {
                comp.Active.RemoveAt(i);
                _popup.PopupEntity(Loc.GetString("cf-affliction-recovered"), uid, uid);
                continue;
            }

            // No fresh dose of the lower stage's harm, and its next save comes when it would have.
            active.Stage += change;
        }

        RefreshMarkers(uid, comp);
    }
}
