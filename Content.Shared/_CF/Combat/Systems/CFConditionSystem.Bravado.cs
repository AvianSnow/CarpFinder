using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Combat;

/// <summary>Present only while the current panache grant is limited to one real-time round.</summary>
[RegisterComponent]
public sealed partial class CFTemporaryPanacheComponent : Component
{
    public TimeSpan Expires;
}

public sealed partial class CFConditionSystem
{
    public void Bravado(EntityUid user, CFDegree degree)
    {
        if (!_net.IsServer || !TryComp(user, out CFCombatOptionsComponent? options) || !options.PanacheStyle)
            return;

        if (degree.IsSuccess())
        {
            GainPanache(user);
            return;
        }

        // An ordinary failure can refresh an existing temporary grant, never shorten a lasting one.
        if (degree != CFDegree.Failure || options.Panache && !HasComp<CFTemporaryPanacheComponent>(user))
            return;

        EnsureComp<CFTemporaryPanacheComponent>(user).Expires = _timing.CurTime + CFBonusSystem.Round;
        options.Panache = true;
        Dirty(user, options);
        _popup.PopupEntity(Loc.GetString("cf-leading-dance-bravado"), user, user);
    }

    private void UpdateTemporaryPanache(TimeSpan now)
    {
        var query = EntityQueryEnumerator<CFTemporaryPanacheComponent>();
        while (query.MoveNext(out var user, out var temporary))
        {
            if (TryComp(user, out CFCombatOptionsComponent? options) && options.Panache)
            {
                if (now < temporary.Expires && options.PanacheStyle)
                    continue;

                options.Panache = false;
                Dirty(user, options);
            }

            RemComp<CFTemporaryPanacheComponent>(user);
        }
    }
}
