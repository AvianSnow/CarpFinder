using Robust.Shared.GameStates;

namespace Content.Shared.CF.Combat;

/// <summary>
/// A <see cref="CFWeaponComponent"/> that shoots. Projectiles fired from it resolve remaster Strikes on hit.
/// Ammunition is the stock SS14 projectile pipeline (arrows nocked into the bow's slot, bolts, and so on).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFRangedWeaponComponent : Component
{
    /// <summary>Range increment in feet (longbow 100). Each increment past the first is −2; past the sixth you cannot hit.</summary>
    [DataField, AutoNetworkedField]
    public int RangeIncrementFeet = 100;

    /// <summary>
    /// Actions it takes to load (crossbow 1, heavy crossbow 2). With 0 (a bow) the next round is nocked by itself after
    /// each shot. Otherwise the player loads it with use in hand, paying this. A monster with
    /// <see cref="CFArrowSupplyComponent"/> pays it with each shot instead. See <see cref="CFReloadSystem"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Reload;

    /// <summary>A misfire has jammed it. It cannot be loaded or fired until the jam is cleared, which takes 1 action.</summary>
    [DataField, AutoNetworkedField]
    public bool Jammed;

    /// <summary>Sabotage damages a mechanism only as far as its Broken Threshold.</summary>
    [DataField, AutoNetworkedField] public int MechanismDamage;

    /// <summary>A critical failure protects the item from the same rogue for this one-day round.</summary>
    [DataField] public HashSet<EntityUid> SabotageImmune = new();
}
