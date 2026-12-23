using Content.Shared.CF.Actions;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Nocks a monster's next arrow, in the same tick as the shot. Anyone else's bow (reload 0) is nocked from what they carry
/// a moment later, by <see cref="CFReloadSystem.ScheduleNock"/>.
/// </summary>
public sealed partial class CFArrowSupplySystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFReloadSystem _reload = default!;

    /// <summary>The sharpshooter pays for a separate reload after moving. A player retains the ordinary monster supply.</summary>
    public bool RunningReload(EntityUid user, EntityUid weapon)
    {
        return HasComp<CFHobgoblinArcherComponent>(user) && !HasComp<ActorComponent>(user)
            && CompOrNull<CFWeaponComponent>(weapon)?.Group == CFWeaponGroup.Crossbow
            && HasComp<CFArrowSupplyComponent>(user);
    }

    public bool HasReload(EntityUid user, EntityUid weapon)
    {
        return RunningReload(user, weapon) && Comp<CFArrowSupplyComponent>(user).Arrows > 0;
    }

    public bool TryRunningReload(EntityUid user, EntityUid weapon)
    {
        if (!_net.IsServer || !HasReload(user, weapon)
            || !EntityManager.System<SharedGunSystem>().TryGetGun(user, out var gun) || gun.Owner != weapon
            || !TryComp(weapon, out ContainerAmmoProviderComponent? ammo))
            return false;

        var count = new GetAmmoCountEvent();
        RaiseLocalEvent(weapon, ref count);
        var actions = EntityManager.System<CFActionPoolSystem>();
        var supply = Comp<CFArrowSupplyComponent>(user);
        if (count.Count != 0 || !actions.CanAffordActions(user, 1)
            || !TrySpawnInContainer(supply.Ammo, weapon, ammo.Container, out _))
            return false;

        supply.Arrows--;
        actions.TrySpendActions(user, 1, stealthy: true);
        return true;
    }

    /// <summary>
    /// At once and not on a timer: stock HTN drops a gun it finds empty, so a bow must never be seen between arrows.
    /// <c>GunComponent</c> and this event are a taken pair, in <c>CFActionPoolSystem</c>.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnShot(Entity<CFRangedWeaponComponent> weapon, ref GunShotEvent args)
    {
        if (_net.IsClient || RunningReload(args.User, weapon) || !TryComp(weapon, out ContainerAmmoProviderComponent? ammo))
            return;

        if (TryComp(args.User, out CFArrowSupplyComponent? supply) && supply.Arrows > 0)
        {
            if (TrySpawnInContainer(supply.Ammo, weapon, ammo.Container, out _))
                supply.Arrows--;

            return;
        }

        _reload.ScheduleNock(weapon, args.User);
    }
}
