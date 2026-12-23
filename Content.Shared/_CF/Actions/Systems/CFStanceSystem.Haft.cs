using Content.Shared.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Actions;

public sealed partial class CFStanceSystem
{
    private static readonly EntProtoId HaftStrikeId = "CFActHaftStrike";
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;

    private bool TryHaftWeapon(EntityUid user, out EntityUid weapon)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<CFMeleeWeaponComponent>(held)
                && CompOrNull<CFWeaponComponent>(held) is
                {
                    Hands: CFWeaponHands.Two,
                    Group: CFWeaponGroup.Hammer or CFWeaponGroup.Spear or CFWeaponGroup.Polearm,
                }
                && CompOrNull<WieldableComponent>(held)?.Wielded == true)
            {
                weapon = held;
                return true;
            }
        }

        weapon = default;
        return false;
    }

    [SubscribeLocalEvent]
    private void OnHaftUnwielded(Entity<CFMeleeWeaponComponent> ent, ref ItemUnwieldedEvent args)
    {
        if (_net.IsServer && CompOrNull<CFActiveStanceComponent>(args.User)?.HaftStrike != null)
            CheckHands(args.User);
    }

    public bool InHaftStance(EntityUid user)
    {
        return CompOrNull<CFActiveStanceComponent>(user)?.HaftStrike != null && TryHaftWeapon(user, out _);
    }

    /// <summary>
    /// Build the club profile from the stance action. Read the main weapon's fundamental runes
    /// on each attack so that changing a rune takes effect without re-entering the stance.
    /// </summary>
    public bool TryHaftStrike(EntityUid user, out CFStrikeWeaponStats stats, out EntityUid haft, EntityUid? main = null)
    {
        stats = default;
        haft = default;
        if (CompOrNull<CFActiveStanceComponent>(user)?.HaftStrike is not { } action
            || !TryHaftWeapon(user, out var weapon) || main != null && main != weapon
            || !_weapons.TryStats(weapon, out var head))
            return false;

        haft = action;
        stats = new CFStrikeWeaponStats(1 + head.Striking, 4, "Bludgeoning", "SimpleWeapons",
            _weapons.Traits(action), Potency: head.Potency, Striking: head.Striking, Item: action)
        {
            AttackGroup = CFWeaponGroup.Club,
        };
        return true;
    }
}
