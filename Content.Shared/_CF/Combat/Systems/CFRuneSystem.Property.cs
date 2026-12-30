using Content.Shared.CF.Traits;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>Which property runes fit on what, and reinforcing runes on shields.</summary>
public sealed partial class CFRuneSystem
{
    private const string ClanDagger = "CFClanDagger";

    /// <summary>By grade: added to Hardness, Hit Points and Broken Threshold, and how high each can go. GM Core's table.</summary>
    private static readonly (int Hardness, int Hp, int Broken, int MaxHardness, int MaxHp, int MaxBroken)[] Reinforcing =
    {
        default,
        (3, 44, 22, 8, 64, 32),
        (3, 52, 26, 10, 80, 40),
        (3, 64, 32, 13, 104, 52),
    };

    /// <summary>Whether the item can take this rune, in a free slot or in place of a lower grade of the same rune.</summary>
    public bool CanHold(EntityUid target, CFPropertyRunePrototype rune)
    {
        if (!Suits(target, rune))
            return false;

        switch (rune.On)
        {
            case CFRuneHost.Weapon:
                return TryComp(target, out CFWeaponRunesComponent? weapon) && HasRoom(weapon.Property, weapon.Potency, rune);
            case CFRuneHost.Armor:
                return TryComp(target, out CFArmorRunesComponent? armor) && HasRoom(armor.Property, armor.Potency, rune);
            default:
                // Whatever is there gives way, but not to itself or to a lower grade.
                return !TryComp(target, out CFAccessoryRuneComponent? had)
                       || had.Rune != rune.ID
                       && (!_prototypes.TryIndex(had.Rune, out var old) || old.Family == null || old.Family != rune.Family || old.Level < rune.Level);
        }
    }

    private bool HasRoom(List<ProtoId<CFPropertyRunePrototype>> runes, int potency, CFPropertyRunePrototype rune)
    {
        foreach (var id in runes)
        {
            if (id == rune.ID)
                return false;

            if (rune.Family != null && _prototypes.TryIndex(id, out var other) && other.Family == rune.Family)
                return other.Level < rune.Level;
        }

        return runes.Count < potency;
    }

    /// <summary>Whether this is the sort of thing the rune is made for, whatever is on it already.</summary>
    public bool Suits(EntityUid target, CFPropertyRunePrototype rune)
    {
        switch (rune.On)
        {
            case CFRuneHost.Weapon:
                return TryComp(target, out CFWeaponComponent? weapon)
                       && weapon.Group != CFWeaponGroup.Bomb
                       && (!rune.MeleeOnly || !HasComp<CFRangedWeaponComponent>(target))
                       && (!rune.ThrownOnly || _weapons.ThrownIncrement(target) > 0)
                       && (rune.DamageTypes.Count == 0 || DealsOneOf(target, weapon, rune.DamageTypes))
                       && (rune.NeedsTrait is not { } trait || CompOrNull<CFTraitComponent>(target)?.HasTrait(trait) == true);
            case CFRuneHost.Armor:
                return TryComp(target, out CFArmorComponent? armor)
                       && (rune.Armor.Count == 0 || rune.Armor.Contains(armor.Category));
            case CFRuneHost.ClanDagger:
                return MetaData(target).EntityPrototype?.ID == ClanDagger;
            default:
                // Not a sword on a belt, and not a backpack: something put on.
                if (!TryComp(target, out ClothingComponent? clothing)
                    || HasComp<CFWeaponComponent>(target)
                    || HasComp<CFShieldComponent>(target)
                    || HasComp<CFArmorComponent>(target))
                {
                    return false;
                }

                var feet = (clothing.Slots & SlotFlags.FEET) != 0;
                return rune.On == CFRuneHost.Footwear
                    ? feet
                    : (clothing.Slots & (SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING | SlotFlags.NECK | SlotFlags.HEAD | SlotFlags.GLOVES | SlotFlags.MASK | SlotFlags.FEET)) != 0;
        }
    }

    private bool DealsOneOf(EntityUid target, CFWeaponComponent weapon, List<string> types)
    {
        if (types.Contains(weapon.DamageType.Id))
            return true;

        foreach (var versatile in _weapons.Traits(target).Versatile)
        {
            if (types.Contains(versatile))
                return true;
        }

        return false;
    }

    private void PutProperty(EntityUid target, CFPropertyRunePrototype rune, EntityUid crafter)
    {
        switch (rune.On)
        {
            case CFRuneHost.Weapon:
                Put(EnsureComp<CFWeaponRunesComponent>(target).Property, rune);
                break;
            case CFRuneHost.Armor:
                Put(EnsureComp<CFArmorRunesComponent>(target).Property, rune);
                break;
            default:
                var accessory = EnsureComp<CFAccessoryRuneComponent>(target);
                accessory.Rune = rune.ID;
                Dirty(target, accessory);
                break;
        }

        // It knows the blood of whoever put it there.
        if (rune.ID == CFAuthorizedWeaponComponent.Rune)
            EnsureComp<CFAuthorizedWeaponComponent>(target).Wielder = crafter;
    }

    private void Put(List<ProtoId<CFPropertyRunePrototype>> runes, CFPropertyRunePrototype rune)
    {
        for (var i = 0; i < runes.Count; i++)
        {
            if (rune.Family == null || !_prototypes.TryIndex(runes[i], out var other) || other.Family != rune.Family)
                continue;

            runes[i] = rune.ID;
            return;
        }

        runes.Add(rune.ID);
    }

    private bool CanReinforce(EntityUid target, int grade)
    {
        if (!TryComp(target, out CFShieldComponent? shield) || grade <= 0 || grade >= Reinforcing.Length)
            return false;

        var had = CompOrNull<CFReinforcingRuneComponent>(target);
        if ((had?.Grade ?? 0) >= grade)
            return false;

        // One that would change nothing, as on a sturdy shield, is not wasted.
        var (hardness, hp, _) = Reinforced(had?.Hardness ?? shield.Hardness, had?.MaxHp ?? shield.MaxHp, had?.BrokenThreshold ?? shield.BrokenThreshold, grade);
        return hardness > shield.Hardness || hp > shield.MaxHp;
    }

    private static (int Hardness, int Hp, int Broken) Reinforced(int hardness, int hp, int broken, int grade)
    {
        var rune = Reinforcing[grade];
        return (Math.Max(hardness, Math.Min(hardness + rune.Hardness, rune.MaxHardness)),
            Math.Max(hp, Math.Min(hp + rune.Hp, rune.MaxHp)),
            Math.Max(broken, Math.Min(broken + rune.Broken, rune.MaxBroken)));
    }

    private void Reinforce(EntityUid target, int grade)
    {
        if (!TryComp(target, out CFShieldComponent? shield))
            return;

        if (!TryComp(target, out CFReinforcingRuneComponent? rune))
        {
            rune = EnsureComp<CFReinforcingRuneComponent>(target);
            rune.Hardness = shield.Hardness;
            rune.MaxHp = shield.MaxHp;
            rune.BrokenThreshold = shield.BrokenThreshold;
        }

        var hurt = shield.MaxHp - shield.CurrentHp;
        rune.Grade = grade;
        (shield.Hardness, shield.MaxHp, shield.BrokenThreshold) = Reinforced(rune.Hardness, rune.MaxHp, rune.BrokenThreshold, grade);
        shield.Hp = shield.MaxHp - hurt;
        Dirty(target, rune);
        Dirty(target, shield);
    }
}
