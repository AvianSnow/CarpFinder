using Content.Shared.CF.Items;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.GameStates;

namespace Content.Shared.CF.Combat;

/// <summary>
/// The spines of a Spined Shield. Each one snaps off to take some of the damage a Shield Block leaves for the shield, or
/// flies as a missile (<c>spendsSpine</c> on an effect action). They grow back at a long rest.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSpinesComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Spines = 5;

    [DataField, AutoNetworkedField]
    public int Most = 5;

    /// <summary>How much of the shield's damage one spine takes.</summary>
    [DataField]
    public int Absorbs = 6;
}

public sealed partial class CFSpinesSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>A shield in either hand with a spine left on it.</summary>
    public bool TryGet(EntityUid user, out Entity<CFSpinesComponent> shield)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!TryComp(held, out CFSpinesComponent? spines) || spines.Spines <= 0)
                continue;

            shield = (held, spines);
            return true;
        }

        shield = default;
        return false;
    }

    public void Break(Entity<CFSpinesComponent> shield, int count)
    {
        shield.Comp.Spines = Math.Max(0, shield.Comp.Spines - count);
        Dirty(shield);
    }

    /// <summary>One spine goes for each <see cref="CFSpinesComponent.Absorbs"/> damage. Returns what is left for the shield.</summary>
    public int Absorb(Entity<CFSpinesComponent> shield, EntityUid user, int damage)
    {
        var broken = Math.Min(shield.Comp.Spines, damage / Math.Max(1, shield.Comp.Absorbs));
        if (broken <= 0)
            return damage;

        Break(shield, broken);
        _popup.PopupEntity(Loc.GetString("cf-spines-snap", ("count", broken), ("left", shield.Comp.Spines)), user);
        return damage - broken * shield.Comp.Absorbs;
    }

    [SubscribeLocalEvent]
    private void OnRested(Entity<CFSpinesComponent> ent, ref CFItemRestedEvent args)
    {
        ent.Comp.Spines = ent.Comp.Most;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFSpinesComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-spines-examine", ("count", ent.Comp.Spines), ("most", ent.Comp.Most)));
    }
}
