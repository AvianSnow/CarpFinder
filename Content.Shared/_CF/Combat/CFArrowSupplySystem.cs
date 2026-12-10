using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Network;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Nocks a monster's next arrow, in the same tick as the shot. Anyone else's bow (reload 0) is nocked from what they carry
/// a moment later, by <see cref="CFReloadSystem.ScheduleNock"/>.
/// </summary>
public sealed partial class CFArrowSupplySystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFReloadSystem _reload = default!;

    /// <summary>
    /// At once and not on a timer: stock HTN drops a gun it finds empty, so a bow must never be seen between arrows.
    /// <c>GunComponent</c> and this event are a taken pair, in <c>CFActionPoolSystem</c>.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnShot(Entity<CFRangedWeaponComponent> weapon, ref GunShotEvent args)
    {
        if (_net.IsClient || !TryComp(weapon, out ContainerAmmoProviderComponent? ammo))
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
