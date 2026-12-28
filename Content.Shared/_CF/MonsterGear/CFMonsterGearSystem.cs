using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Harvest;
using Content.Shared.CF.Traits;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.MonsterGear;

/// <summary>
/// Working monster parts into weapons and armor, after Battlezoo Bestiary. Refining raises the item: its potency,
/// striking and resilient are written to the rune components everything already reads. Imbuing puts in a power that fits
/// the monster the parts came from. An item takes runes or parts, never both. The workbench asks for all of it
/// (<c>CFWorkbenchSystem</c>), and only the server changes an item.
/// </summary>
public sealed partial class CFMonsterGearSystem : EntitySystem
{
    private const string ResistanceSource = "monster-gear";
    private static readonly EntProtoId Trophies = "CFMonsterParts";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFCraftingSystem _crafting = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFWeaponSystem _weapons = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Whether this is a weapon or armor parts can go in, or null. Not a shield, a bomb or anything in a stack.</summary>
    public CFGearKind? KindOf(EntityUid item)
    {
        if (HasComp<StackComponent>(item) || HasComp<CFShieldComponent>(item))
            return null;

        if (HasComp<CFArmorComponent>(item))
            return CFGearKind.Armor;

        return TryComp(item, out CFWeaponComponent? weapon) && weapon.Group != CFWeaponGroup.Bomb && !weapon.Improvised
            ? CFGearKind.Weapon
            : null;
    }

    /// <summary>The locale id of why no parts can go in this item, or null when they can.</summary>
    public string? WhyNot(EntityUid item)
    {
        if (KindOf(item) == null)
            return "cf-gear-blocked-kind";

        return !HasComp<CFMonsterGearComponent>(item) && HasRunes(item) ? "cf-gear-blocked-runes" : null;
    }

    private bool HasRunes(EntityUid item)
    {
        return TryComp(item, out CFWeaponRunesComponent? weapon)
               && (weapon.Potency > 0 || weapon.Striking > 0 || weapon.Property.Count > 0)
               || TryComp(item, out CFArmorRunesComponent? armor) && (armor.Potency > 0 || armor.Resilient > 0);
    }

    public int Level(EntityUid item)
    {
        return CFMonsterGearRules.LevelOf(CompOrNull<CFMonsterGearComponent>(item)?.Refined ?? 0);
    }

    /// <summary>The highest level this creature can work an item to: its own.</summary>
    public int LevelCap(EntityUid user)
    {
        return Math.Clamp(CompOrNull<CFCombatantComponent>(user)?.Level ?? 0, 0, CFMonsterGearRules.MaxLevel);
    }

    public bool IsTrained(EntityUid user)
    {
        return _crafting.Rank(user) >= CFProficiencyRank.Trained;
    }

    /// <summary>What this part adds to an item in these hands, in copper. 0 for anything that is not a monster's trophies.</summary>
    public int Credit(EntityUid user, EntityUid part)
    {
        return TryComp(part, out CFMonsterPartComponent? comp) && !TerminatingOrDeleted(part)
            ? (int) ((long) comp.GearCopper * Percent(user) / 100)
            : 0;
    }

    private int Percent(EntityUid user)
    {
        return IsTrained(user) ? 100 : CFMonsterGearRules.UntrainedPercent;
    }

    /// <summary>
    /// Whether these parts can go to this power: from a monster with the energy's trait or that dealt its damage, or for
    /// a bane from a creature of the type it is against.
    /// </summary>
    public bool Fits(EntityUid part, ProtoId<CFImbuedPowerPrototype> power, ProtoId<CFTraitPrototype>? against)
    {
        if (!TryComp(part, out CFMonsterPartComponent? comp) || !_prototypes.TryIndex(power, out var proto))
            return false;

        if (proto.DamageType is not { } type)
            return against is { } quarry && proto.Against.Contains(quarry) && comp.Traits.Contains(quarry);

        if (comp.Traits.Contains(type.Id))
            return true;

        foreach (var dealt in comp.Damage)
        {
            if (dealt.Equals(type.Id, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static CFImbuedPower? Find(CFMonsterGearComponent? gear, ProtoId<CFImbuedPowerPrototype> power, ProtoId<CFTraitPrototype>? against)
    {
        return gear?.Powers.Find(p => p.Power == power && p.Against == against);
    }

    /// <summary>How much more copper refining can put in the item for this user.</summary>
    public int RoomToRefine(EntityUid user, EntityUid item)
    {
        if (WhyNot(item) != null)
            return 0;

        var have = CompOrNull<CFMonsterGearComponent>(item)?.Refined ?? 0;
        return Math.Max(0, CFMonsterGearRules.Cost(LevelCap(user)) - have);
    }

    /// <summary>
    /// How much more copper this power can take in this item, new or not. 0 when the item cannot hold it. A power goes no
    /// higher than its item or its maker.
    /// </summary>
    public int RoomToImbue(EntityUid user, EntityUid item, ProtoId<CFImbuedPowerPrototype> power, ProtoId<CFTraitPrototype>? against)
    {
        if (WhyNot(item) != null
            || !TryComp(item, out CFMonsterGearComponent? gear)
            || !_prototypes.TryIndex(power, out var proto)
            || KindOf(item) != proto.Gear)
            return 0;

        var level = Level(item);
        var held = Find(gear, power, against);
        if (held == null && gear.Powers.Count >= CFMonsterGearRules.Slots(proto.Gear, level))
            return 0;

        return Math.Max(0, CFMonsterGearRules.Cost(Math.Min(level, LevelCap(user))) - (held?.Copper ?? 0));
    }

    /// <summary>Works parts into the item and returns the copper it gained. It takes no more than it needs.</summary>
    public int Refine(EntityUid user, EntityUid item, IEnumerable<EntityUid> parts)
    {
        var gained = Take(user, parts, RoomToRefine(user, item));
        if (gained <= 0)
            return 0;

        var gear = EnsureComp<CFMonsterGearComponent>(item);
        gear.Refined += gained;
        Dirty(item, gear);
        WriteRunes(item, gear);
        return gained;
    }

    /// <summary>Works the parts that fit a power into it and returns the copper it gained.</summary>
    public int Imbue(
        EntityUid user,
        EntityUid item,
        ProtoId<CFImbuedPowerPrototype> power,
        ProtoId<CFTraitPrototype>? against,
        IEnumerable<EntityUid> parts)
    {
        var room = RoomToImbue(user, item, power, against);
        var fitting = new List<EntityUid>();
        foreach (var part in parts)
        {
            if (Fits(part, power, against))
                fitting.Add(part);
        }

        var gained = Take(user, fitting, room);
        if (gained <= 0 || !TryComp(item, out CFMonsterGearComponent? gear))
            return 0;

        var held = Find(gear, power, against);
        if (held == null)
        {
            held = new CFImbuedPower { Power = power, Against = against };
            gear.Powers.Add(held);
        }

        held.Copper += gained;
        Dirty(item, gear);
        return gained;
    }

    /// <summary>Uses up parts worth up to <paramref name="room"/> to the item. The last one keeps what was not needed.</summary>
    private int Take(EntityUid user, IEnumerable<EntityUid> parts, int room)
    {
        var gained = 0;
        foreach (var part in parts)
        {
            var left = room - gained;
            if (left <= 0)
                break;

            var credit = Credit(user, part);
            if (credit <= 0)
                continue;

            if (credit <= left)
            {
                gained += credit;
                QueueDel(part);
                // Nothing may count it again before the deletion.
                Comp<CFMonsterPartComponent>(part).GearCopper = 0;
                continue;
            }

            var percent = Percent(user);
            Shrink(part, (int) (((long) left * 100 + percent - 1) / percent));
            gained = room;
        }

        return gained;
    }

    /// <summary>Takes this much of a part's worth away. What it sells for and grinds into shrink with it.</summary>
    private void Shrink(EntityUid part, int used)
    {
        var comp = Comp<CFMonsterPartComponent>(part);
        var before = comp.GearCopper;
        comp.GearCopper = Math.Max(0, before - used);
        if (TryComp(part, out CFPartsValueComponent? worth))
        {
            worth.CopperPerUnit = (int) ((long) worth.CopperPerUnit * comp.GearCopper / before);
            Dirty(part, worth);
        }

        if (!TryComp(part, out CFRefinableComponent? refinable))
            return;

        var share = (float) comp.GearCopper / before;
        foreach (var (reagent, units) in new Dictionary<ProtoId<Content.Shared.Chemistry.Reagent.ReagentPrototype>, FixedPoint2>(refinable.Yields))
        {
            refinable.Yields[reagent] = FixedPoint2.New(MathF.Floor(units.Float() * share * 10f) / 10f);
        }

        Dirty(part, refinable);
    }

    private void WriteRunes(EntityUid item, CFMonsterGearComponent gear)
    {
        var level = CFMonsterGearRules.LevelOf(gear.Refined);
        if (KindOf(item) == CFGearKind.Weapon)
        {
            var weapon = EnsureComp<CFWeaponRunesComponent>(item);
            weapon.Potency = CFMonsterGearRules.WeaponPotency(level);
            weapon.Striking = CFMonsterGearRules.Striking(level);
            Dirty(item, weapon);
            return;
        }

        var armor = EnsureComp<CFArmorRunesComponent>(item);
        armor.Potency = CFMonsterGearRules.ArmorPotency(level);
        armor.Resilient = CFMonsterGearRules.Resilient(level);
        Dirty(item, armor);
    }

    /// <summary>
    /// Takes the item apart: it is plain again, and half of what went in comes back beside it, one lot from the refining
    /// and one from each power, which still fits that power.
    /// </summary>
    public List<EntityUid> Salvage(EntityUid item)
    {
        var back = new List<EntityUid>();
        if (!TryComp(item, out CFMonsterGearComponent? gear))
            return back;

        AddLot(back, item, gear.Refined, null, null);
        foreach (var power in gear.Powers)
        {
            AddLot(back, item, power.Copper, _prototypes.Index(power.Power).DamageType, power.Against);
        }

        RemComp<CFWeaponRunesComponent>(item);
        RemComp<CFArmorRunesComponent>(item);
        RemComp<CFMonsterGearComponent>(item);
        return back;
    }

    private void AddLot(List<EntityUid> back, EntityUid item, int copper, ProtoId<CFDamageTypePrototype>? type, ProtoId<CFTraitPrototype>? trait)
    {
        var worth = copper * CFMonsterGearRules.SalvagePercent / 100;
        if (worth <= 0)
            return;

        var part = SpawnAtPosition(Trophies, _transform.GetMoverCoordinates(item));
        var from = EnsureComp<CFMonsterPartComponent>(part);
        from.GearCopper = worth;
        if (type is { } dealt)
            from.Damage.Add(dealt.Id);
        if (trait is { } kind)
            from.Traits.Add(kind);

        var value = EnsureComp<CFPartsValueComponent>(part);
        value.CopperPerUnit = worth;
        Dirty(part, value);

        var refinable = EnsureComp<CFRefinableComponent>(part);
        refinable.Yields = CFEssenceRules.Yields(from.Traits, from.Damage, 0, worth);
        Dirty(part, refinable);
        back.Add(part);
    }

    /// <summary>What a weapon's powers do to a creature it has just hit, with the Strike's degree.</summary>
    public void RunPowers(EntityUid user, EntityUid target, EntityUid weapon, CFDegree degree)
    {
        if (!TryComp(weapon, out CFMonsterGearComponent? gear))
            return;

        foreach (var power in gear.Powers)
        {
            if (!Exists(target)
                || !_prototypes.TryIndex(power.Power, out var proto)
                || proto.TierAt(CFMonsterGearRules.LevelOf(power.Copper)) is not { } tier
                || power.Against is { } quarry && CompOrNull<CFTraitComponent>(target)?.HasTrait(quarry) != true)
                continue;

            var args = new CFEffectArgs
            {
                User = user,
                Source = weapon,
                Target = target,
                Position = Transform(target).Coordinates,
                Degree = degree,
                Defense = CFDefenseType.ArmorClass,
            };

            // A bane has no energy of its own: it is more of what the weapon deals.
            if (proto.DamageType == null && _weapons.TryStats(weapon, out var stats)
                && CFDamageTypes.TryResolve(_prototypes, stats.DamageType, out var type))
                args.DamageTypeOverride = type.ID;

            _effects.Run(tier.OnHit, args);
            if (degree == CFDegree.CriticalSuccess)
                _effects.Run(tier.OnCriticalHit, args);
        }
    }

    /// <summary>Gives a creature the wards of the armor it wears, or takes them away when it wears none.</summary>
    public void RefreshWards(EntityUid mob, EntityUid? worn)
    {
        _bonuses.RemoveResistancesFrom(mob, ResistanceSource);
        if (!TryComp(worn, out CFMonsterGearComponent? gear))
            return;

        foreach (var power in gear.Powers)
        {
            var amount = CFMonsterGearRules.Resistance(CFMonsterGearRules.LevelOf(power.Copper));
            if (amount > 0 && _prototypes.TryIndex(power.Power, out var proto) && proto is { Gear: CFGearKind.Armor, DamageType: { } type })
                _bonuses.AddSourcedResistance(mob, ResistanceSource, new CFActiveResistance { DamageType = type, Amount = amount });
        }
    }

    /// <summary>A damage or creature type as it reads in a sentence.</summary>
    public string KindName(CFImbuedPowerPrototype power, ProtoId<CFTraitPrototype>? against)
    {
        if (power.DamageType is { } type)
            return Loc.GetString(_prototypes.Index(type).Name).ToLowerInvariant();

        return against?.Id.ToLowerInvariant() ?? string.Empty;
    }

    public string PowerName(CFImbuedPowerPrototype power, ProtoId<CFTraitPrototype>? against)
    {
        var name = Loc.GetString(power.Name, ("kind", KindName(power, against)));
        return name.Length == 0 ? name : name.Substring(0, 1).ToUpperInvariant() + name.Substring(1);
    }

    /// <summary>What a power does at a level, in a line, or null when that is nothing yet.</summary>
    public string? Describe(CFImbuedPowerPrototype power, ProtoId<CFTraitPrototype>? against, int level)
    {
        var kind = KindName(power, against);
        if (power.Gear == CFGearKind.Armor)
        {
            var amount = CFMonsterGearRules.Resistance(level);
            return amount == 0 ? null : Loc.GetString("cf-gear-tier-ward", ("amount", amount), ("kind", kind));
        }

        return power.TierAt(level) is { } tier ? Loc.GetString(tier.Summary, ("kind", kind)) : null;
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFMonsterGearComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(CFMonsterGearSystem)))
        {
            args.PushMarkup(Loc.GetString("cf-gear-examine", ("level", CFMonsterGearRules.LevelOf(ent.Comp.Refined))));
            foreach (var power in ent.Comp.Powers)
            {
                if (!_prototypes.TryIndex(power.Power, out var proto))
                    continue;

                var level = CFMonsterGearRules.LevelOf(power.Copper);
                args.PushMarkup(Loc.GetString("cf-gear-examine-power",
                    ("power", PowerName(proto, power.Against)),
                    ("level", level),
                    ("does", Describe(proto, power.Against, level) ?? Loc.GetString("cf-gear-examine-nothing"))));
            }
        }
    }
}
