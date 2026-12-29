using Content.Shared.CF.Checks;
using Content.Shared.Hands;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>
/// A weapon that remembers the last creature to hurt its wielder with an attack. For a turn, the next damage it deals to
/// that creature has a circumstance bonus (Retribution Axe).
/// </summary>
[RegisterComponent]
public sealed partial class CFRetributionComponent : Component
{
    [DataField]
    public int Bonus = 2;

    [DataField]
    public float Seconds = 6f;

    [ViewVariables]
    public EntityUid? Foe;

    [ViewVariables]
    public TimeSpan Until;

    public int BonusAgainst(EntityUid target, TimeSpan now) => Foe == target && now < Until ? Bonus : 0;
}

/// <summary>On whoever holds a <see cref="CFRetributionComponent"/> weapon, so that it hears of the harm done to them.</summary>
[RegisterComponent]
public sealed partial class CFRetributionHolderComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> Weapons = new();
}

public sealed partial class CFRetributionSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnHeld(Entity<CFRetributionComponent> ent, ref GotEquippedHandEvent args)
    {
        if (_net.IsServer)
            EnsureComp<CFRetributionHolderComponent>(args.User).Weapons.Add(ent);
    }

    [SubscribeLocalEvent]
    private void OnLetGo(Entity<CFRetributionComponent> ent, ref GotUnequippedHandEvent args)
    {
        ent.Comp.Foe = null;
        if (!TryComp(args.User, out CFRetributionHolderComponent? holder))
            return;

        holder.Weapons.Remove(ent);
        if (holder.Weapons.Count == 0)
            RemComp(args.User, holder);
    }

    [SubscribeLocalEvent]
    private void OnHurt(Entity<CFRetributionHolderComponent> ent, ref CFDamagedEvent args)
    {
        if (!args.Attack || args.Source == ent.Owner)
            return;

        foreach (var weapon in ent.Comp.Weapons)
        {
            if (!TryComp(weapon, out CFRetributionComponent? axe))
                continue;

            if (axe.BonusAgainst(args.Source, _timing.CurTime) == 0)
                _popup.PopupEntity(Loc.GetString("cf-retribution-remembers", ("weapon", weapon)), ent, ent);

            axe.Foe = args.Source;
            axe.Until = _timing.CurTime + TimeSpan.FromSeconds(axe.Seconds);
        }
    }

    /// <summary>One damage roll uses it up.</summary>
    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFRetributionComponent> ent, ref CFStrikeResolvedEvent args)
    {
        if (args.Target == ent.Comp.Foe && args.Degree.IsSuccess())
            ent.Comp.Foe = null;
    }
}
