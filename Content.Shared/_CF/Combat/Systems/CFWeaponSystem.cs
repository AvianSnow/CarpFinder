using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Traits;
using Content.Shared.Examine;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Reads a weapon entity into <see cref="CFStrikeWeaponStats"/>: traits from <c>CFTrait</c>,
/// runes from <see cref="CFWeaponRunesComponent"/>, and the two-hand die while wielded.
/// </summary>
public sealed partial class CFWeaponSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFIdentifySystem _identify = default!;

    /// <summary>Thin wood for bows and thin steel for the mechanisms of crossbows and firearms.</summary>
    public int MechanismHardness(EntityUid item)
    {
        if (!HasComp<CFRangedWeaponComponent>(item))
            return 0;

        return CompOrNull<CFWeaponComponent>(item)?.Group switch
        {
            CFWeaponGroup.Bow => 3,
            CFWeaponGroup.Crossbow or CFWeaponGroup.Firearm => 5,
            _ => 0,
        };
    }

    public bool BrokenMechanism(Entity<CFRangedWeaponComponent> item)
    {
        if (item.Comp.MechanismDamage == 0)
            return false;
        var hardness = MechanismHardness(item);
        return hardness > 0 && item.Comp.MechanismDamage >= hardness * 2;
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFWeaponComponent> ent, ref ComponentStartup args)
    {
        // A CF Strike replaces stock melee damage, so stock's damage verb would show numbers that never land.
        if (TryComp(ent, out MeleeWeaponComponent? melee))
            melee.Hidden = true;
    }

    /// <summary>
    /// The weapon's damage and the examiner's proficiency with it, under the description. The damage adds the
    /// examiner's attribute modifier as a Strike would, so it reads what this creature would roll.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFWeaponComponent> ent, ref ExaminedEvent args)
    {
        if (!TryStats(ent, out var stats) || stats.DamageDice <= 0 || stats.DamageDie <= 0)
            return;

        var typeName = CFDamageTypes.TryResolve(_prototypes, stats.DamageType, out var damageType)
            ? Loc.GetString(damageType.Name)
            : stats.DamageType;

        TryComp(args.Examiner, out CFCombatantComponent? combat);
        var modifier = 0;
        if (TryComp(args.Examiner, out CFAbilityScoreComponent? abilities))
        {
            var finesseDexterity = CompOrNull<CFCombatOptionsComponent>(args.Examiner)?.FinesseDexterity == true;
            modifier = CFMelee.DamageBonus(abilities, stats, combat, finesseDexterity);
        }

        using (args.PushGroup(nameof(CFWeaponSystem), 1))
        {
            // Striking runes add dice nobody sees until the weapon is identified.
            var dice = stats.DamageDice;
            if (stats.Striking > 0 && !_identify.Knows(args.Examiner, ent))
                dice -= stats.Striking;

            args.PushMarkup(Loc.GetString("cf-weapon-examine-damage",
                ("dice", dice),
                ("die", stats.DamageDie),
                ("modifier", modifier == 0 ? string.Empty : modifier.ToString("+0;-0")),
                ("type", typeName)));

            if (combat == null)
                return;

            var rank = Rank(combat, stats);
            args.PushMarkup(Loc.GetString("cf-weapon-examine-proficiency",
                ("rankText", RankText(rank)),
                ("category", ent.Comp.Category.ToString())));
        }
    }

    /// <summary>A proficiency rank as one coloured word, for examine text.</summary>
    public static string RankText(CFProficiencyRank rank)
    {
        return Robust.Shared.Localization.Loc.GetString("cf-examine-rank", ("rank", rank.ToString()));
    }

    /// <summary>Use the actual weapon's rune and proficiency, before spells modify its dice.</summary>
    public (int Weapon, int Spirit) SpecializationDamage(
        CFCombatantComponent combat,
        CFCombatOptionsComponent? options,
        CFStrikeWeaponStats weapon)
    {
        if (options == null)
            return default;

        var damage = options.RunicOptimization && weapon.Striking > 0 ? weapon.Striking + 1 : 0;
        if (!options.WeaponSpecialization && !options.SpiritStriking)
            return (damage, 0);

        var bonus = Rank(combat, weapon) switch
        {
            CFProficiencyRank.Expert => 2,
            CFProficiencyRank.Master => 3,
            CFProficiencyRank.Legendary => 4,
            _ => 0,
        };
        return (damage + (options.WeaponSpecialization ? bonus : 0), options.SpiritStriking ? bonus : 0);
    }

    public CFWeaponTraits Traits(EntityUid weapon)
    {
        if (!TryComp(weapon, out CFTraitComponent? traits))
            return CFWeaponTraits.None;

        HashSet<ProtoId<CFTraitPrototype>>? more = null;
        foreach (var rune in PropertyRunes(weapon))
        {
            if (rune.Traits.Count == 0)
                continue;

            more ??= new HashSet<ProtoId<CFTraitPrototype>>(traits.Traits);
            more.UnionWith(rune.Traits);
        }

        return CFWeaponTraits.From(_prototypes, more ?? traits.Traits);
    }

    /// <summary>
    /// Strike stats for a weapon. <paramref name="thrown"/> uses the thrown range increment instead of melee.
    /// Returns false when the entity has no <see cref="CFWeaponComponent"/>.
    /// </summary>
    public bool TryStats(EntityUid weapon, out CFStrikeWeaponStats stats, bool thrown = false)
    {
        stats = default;
        if (!TryComp(weapon, out CFWeaponComponent? data))
            return false;

        var traits = Traits(weapon);
        var runes = CompOrNull<CFWeaponRunesComponent>(weapon);
        var striking = Math.Clamp(runes?.Striking ?? 0, 0, 3);
        var potency = Math.Clamp(runes?.Potency ?? 0, 0, 3);
        if (TryComp(weapon, out Content.Shared.CF.Items.CFGloomBladeComponent? gloom)
            && EntityManager.System<Content.Shared.CF.Lighting.CFLightSystem>().LevelAt(weapon) != Content.Shared.CF.Lighting.CFLightLevel.Bright)
        {
            striking = Math.Max(striking, gloom.Striking);
            potency = Math.Max(potency, gloom.Potency);
        }

        if (TryComp(weapon, out CFOiledComponent? oil))
        {
            striking = Math.Max(striking, oil.Striking);
            potency = Math.Max(potency, oil.Potency);
        }

        var die = data.DamageDie;
        if (traits.TwoHand > 0 && TryComp(weapon, out WieldableComponent? wield) && wield.Wielded)
            die = traits.TwoHand;

        var ranged = TryComp(weapon, out CFRangedWeaponComponent? shooter) && !thrown;
        var increment = thrown ? traits.Thrown : shooter?.RangeIncrementFeet ?? 0;

        stats = new CFStrikeWeaponStats(
            data.DamageDice + striking,
            die,
            CompOrNull<CFDamageModeComponent>(weapon)?.Current?.Id ?? data.DamageType,
            data.Category.Proficiency(),
            traits,
            Ranged: ranged || thrown,
            RangeIncrementFeet: increment,
            Potency: potency,
            Striking: striking,
            Reload: ranged ? shooter!.Reload : 0,
            ThrownStrike: thrown,
            Improvised: data.Improvised,
            Item: weapon)
        {
            Bomb = data.Group == CFWeaponGroup.Bomb,
        };
        return true;
    }

    /// <summary>
    /// A creature's proficiency for a Strike: its rank with the weapon's category or group, whichever is better.
    /// A familiar weapon also uses the rank of the simpler category it counts as.
    /// </summary>
    public CFProficiencyRank Rank(CFCombatantComponent combat, CFStrikeWeaponStats weapon)
    {
        var rank = CFDefense.AttackRank(_prototypes, combat, weapon.Proficiency);
        if (weapon.AttackGroup is { } attackGroup)
            return CFDefense.Best(combat, attackGroup.ToString(), rank);
        if (weapon.Item == null && weapon.Traits.Unarmed)
            return CFDefense.Best(combat, CFWeaponGroup.Brawling.ToString(), rank);
        if (weapon.Item is not { } item || !TryComp(item, out CFWeaponComponent? data))
            return rank;

        if (rank < CFProficiencyRank.Expert && combat.WarpriestExpertise
            && MetaData(item).EntityPrototype is { } favored && combat.FavoredWeapons.Contains(favored.ID))
            rank = CFProficiencyRank.Expert;

        // A weapon group's rank (Fighter Weapon Mastery) is one step lower for advanced weapons: master makes them expert.
        var group = CFDefense.Best(combat, GroupOf(item, data).ToString(), CFProficiencyRank.Untrained);
        if (data.Category == CFWeaponCategory.Advanced && group > CFProficiencyRank.Trained)
            group -= 2;

        if (group > rank)
            rank = group;

        // Weapon Trance: a martial weapon is as good as a simple one.
        if (data.Category == CFWeaponCategory.Martial && _timing.CurTime < combat.WeaponTranceUntil)
        {
            var simple = CFDefense.AttackRank(_prototypes, combat, "SimpleWeapons");
            if (simple > rank)
                rank = simple;
        }

        // Alchemical bombs have a training of their own, which an Alchemist has without martial weapons.
        if (data.Group == CFWeaponGroup.Bomb)
        {
            var alchemical = CFDefense.AttackRank(_prototypes, combat, "AlchemicalWeapons");
            if (alchemical >= CFProficiencyRank.Trained)
                return alchemical > rank ? alchemical : rank;
        }

        var counts = data.Category;
        if (MetaData(item).EntityPrototype is { } proto && combat.FamiliarWeapons.Contains(proto.ID))
        {
            counts = CFWeaponCategory.Simple;
            rank = rank < CFProficiencyRank.Trained ? CFProficiencyRank.Trained : rank;
        }
        else if (IsFamiliarByTrait(combat, item)
                 || combat.UnconventionalWeapon is { } chosen && MetaData(item).EntityPrototype?.ID == chosen.Id)
        {
            counts = counts == CFWeaponCategory.Advanced ? CFWeaponCategory.Martial : CFWeaponCategory.Simple;
        }

        if (counts >= data.Category)
            return rank;

        var simpler = CFDefense.AttackRank(_prototypes, combat, counts.Proficiency());
        return simpler > rank ? simpler : rank;
    }

    private bool IsFamiliarByTrait(CFCombatantComponent combat, EntityUid item)
    {
        return combat.FamiliarWeaponTraits.Count > 0
               && TryComp(item, out CFTraitComponent? traits)
               && traits.HasAny(combat.FamiliarWeaponTraits);
    }

    /// <summary>Thrown range increment in feet. 0 when this is not a thrown weapon.</summary>
    public int ThrownIncrement(EntityUid item)
    {
        return HasComp<CFWeaponComponent>(item) ? Traits(item).Thrown : 0;
    }

    /// <summary>
    /// How far an item can be thrown, in tiles. A thrown weapon reaches its last range increment, the same limit
    /// a ranged Strike has. Anything else keeps <paramref name="handRange"/>.
    /// </summary>
    public float ThrowRange(EntityUid item, float handRange)
    {
        var increment = ThrownIncrement(item);
        if (increment <= 0)
            return handRange;

        increment += Comp<CFWeaponComponent>(item).PendingLaunchFeet;
        return increment * CFMelee.MaxRangeIncrements / CFMelee.FeetPerTile;
    }

    /// <summary>
    /// Whether a right-click with this item is a maneuver instead of a wide swing: a shield, or a weapon
    /// with the shove or disarm trait. The sweep trait keeps its wide swing.
    /// </summary>
    public bool ManeuverOnRightClick(EntityUid weapon)
    {
        if (HasComp<CFShieldComponent>(weapon))
            return true;

        var traits = Traits(weapon);
        return !traits.Sweep && (traits.Shove || traits.Disarm || traits.Trip);
    }

    /// <summary>Melee reach in feet: the weapon's own reach, raised by the reach trait.</summary>
    public int ReachFeet(EntityUid weapon)
    {
        var reach = CompOrNull<CFMeleeWeaponComponent>(weapon)?.ReachFeet ?? CFFlanking.DefaultReachFeet;
        return Math.Max(reach, Traits(weapon).Reach);
    }

    /// <summary>The group a weapon counts as, which weapon-weird oil changes.</summary>
    public CFWeaponGroup GroupOf(EntityUid item, CFWeaponComponent weapon)
    {
        return CompOrNull<CFOiledComponent>(item)?.Group ?? weapon.Group;
    }

    /// <summary>The property runes that work, one from an oil included: a weapon or a suit of armor holds as many as its potency.</summary>
    public IEnumerable<CFPropertyRunePrototype> PropertyRunes(EntityUid item)
    {
        if (TryComp(item, out CFWeaponRunesComponent? weapon))
        {
            for (var i = 0; i < weapon.Property.Count && i < Math.Clamp(weapon.Potency, 0, 3); i++)
            {
                if (_prototypes.TryIndex(weapon.Property[i], out var rune))
                    yield return rune;
            }
        }

        if (TryComp(item, out CFArmorRunesComponent? armor))
        {
            for (var i = 0; i < armor.Property.Count && i < Math.Clamp(armor.Potency, 0, 3); i++)
            {
                if (_prototypes.TryIndex(armor.Property[i], out var rune))
                    yield return rune;
            }
        }

        if (TryComp(item, out CFAccessoryRuneComponent? accessory) && _prototypes.TryIndex(accessory.Rune, out var other))
            yield return other;

        if (TryComp(item, out CFOiledComponent? oil) && _prototypes.TryIndex(oil.Rune, out var coat)
            && (weapon == null || !weapon.Property.Contains(coat.ID)))
        {
            yield return coat;
        }
    }

    /// <summary>Whether a rune lets the weapon harm what has no body.</summary>
    public bool GhostTouch(EntityUid weapon)
    {
        foreach (var rune in PropertyRunes(weapon))
        {
            if (rune.GhostTouch)
                return true;
        }

        return false;
    }

    public bool Grievous(EntityUid weapon)
    {
        foreach (var rune in PropertyRunes(weapon))
        {
            if (rune.Grievous)
                return true;
        }

        return false;
    }
}
