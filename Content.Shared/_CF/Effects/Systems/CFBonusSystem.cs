using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Traits;
using Content.Shared.Movement.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>
/// Typed bonuses, fortune on the next attack, action caps, resistances, weaknesses, and persistent damage.
/// Strikes, spell attacks, saves, and skill checks read their totals here.
/// </summary>
public sealed partial class CFBonusSystem : EntitySystem
{
    /// <summary>One round. Persistent damage ticks this often.</summary>
    public static readonly TimeSpan Round = TimeSpan.FromSeconds(6);

    public const int PersistentFlatCheckDc = 15;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFInventorSystem _inventor = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        ExpireBonuses(now);
        ExpireResistances(now);
        TickPersistent(now, frameTime);
    }

    #region Bonuses

    /// <param name="trait">The bonus only counts against a source with this trait.</param>
    /// <param name="skill">With <see cref="CFBonusStat.SkillChecks"/>, the bonus only counts for this skill.</param>
    /// <param name="label">What the chat's Log calls it when it changes a result.</param>
    public void AddBonus(
        EntityUid uid,
        CFBonusStat stat,
        CFBonusType type,
        int value,
        float seconds,
        ProtoId<CFTraitPrototype>? trait = null,
        string? skill = null,
        string? source = null,
        string? label = null)
    {
        if (value == 0)
            return;

        var comp = EnsureComp<CFBonusesComponent>(uid);
        var expires = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));

        // Recasting the same spell refreshes it instead of piling up entries.
        foreach (var bonus in comp.Bonuses)
        {
            if (bonus.Stat != stat
                || bonus.Type != type
                || bonus.Value != value
                || bonus.Trait != trait
                || bonus.Skill != skill
                || bonus.Source != source
                || bonus.Expires == TimeSpan.MaxValue)
            {
                continue;
            }

            if (expires > bonus.Expires)
            {
                bonus.Expires = expires;
                Dirty(uid, comp);
            }

            return;
        }

        comp.Bonuses.Add(new CFActiveBonus
        {
            Stat = stat,
            Type = type,
            Value = value,
            Expires = expires,
            Trait = trait,
            Skill = skill,
            Source = source,
            Label = label,
        });
        Dirty(uid, comp);

        if (stat == CFBonusStat.Speed)
            _speed.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>
    /// A bonus from a character option that never runs out. It is never merged with another entry, because
    /// two untyped bonuses from two feats both count.
    /// </summary>
    /// <param name="source">Set this if the bonus can end, then call <see cref="RemoveBonusesFrom"/>.</param>
    /// <param name="label">
    /// What the chat's Log calls it when it changes a result. Only for one that comes and goes, not for a feat's.
    /// </param>
    public void AddPermanentBonus(
        EntityUid uid,
        CFBonusStat stat,
        CFBonusType type,
        int value,
        ProtoId<CFTraitPrototype>? trait = null,
        string? skill = null,
        string? source = null,
        string? label = null)
    {
        if (value == 0)
            return;

        var comp = EnsureComp<CFBonusesComponent>(uid);
        comp.Bonuses.Add(new CFActiveBonus
        {
            Stat = stat,
            Type = type,
            Value = value,
            Expires = TimeSpan.MaxValue,
            Trait = trait,
            Skill = skill,
            Source = source,
            Label = label,
        });
        Dirty(uid, comp);

        if (stat == CFBonusStat.Speed)
            _speed.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>Ends every bonus added with this <paramref name="source"/>.</summary>
    public void RemoveBonusesFrom(EntityUid uid, string source)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp) || comp.Bonuses.RemoveAll(bonus => bonus.Source == source) == 0)
            return;

        Dirty(uid, comp);
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>
    /// A lasting item bonus from worn equipment (armor potency, resilient). 0 removes it.
    /// It obeys the same stacking as timed bonuses, so mystic armor does not stack with an armor potency rune.
    /// </summary>
    public void SetEquipmentBonus(EntityUid uid, CFEquipmentBonusSlot slot, CFBonusStat stat, int value)
    {
        if (value == 0 && !HasComp<CFBonusesComponent>(uid))
            return;

        var comp = EnsureComp<CFBonusesComponent>(uid);
        comp.Bonuses.RemoveAll(b => b.Equipment == slot);
        Dirty(uid, comp);
        if (value == 0)
            return;

        comp.Bonuses.Add(new CFActiveBonus
        {
            Stat = stat,
            Type = CFBonusType.Item,
            Value = value,
            Expires = TimeSpan.MaxValue,
            Equipment = slot,
        });
    }

    /// <summary>The best bonus plus the worst penalty of one type for a stat.</summary>
    public int TotalOfType(EntityUid uid, CFBonusStat stat, CFBonusType type)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp))
            return 0;

        var best = 0;
        var worst = 0;
        foreach (var bonus in comp.Bonuses)
        {
            if (bonus.Stat != stat || bonus.Type != type || bonus.Trait != null || bonus.Skill != null)
                continue;

            if (type == CFBonusType.Untyped)
                best += bonus.Value;
            else if (bonus.Value > 0)
                best = Math.Max(best, bonus.Value);
            else
                worst = Math.Min(worst, bonus.Value);
        }

        return best + worst;
    }

    /// <summary>What bonuses that only count against certain traits add to a stat, against this creature.</summary>
    public int AgainstSource(EntityUid uid, CFBonusStat stat, EntityUid source)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp)
            || comp.Bonuses.Count == 0
            || !TryComp(source, out CFTraitComponent? traits)
            || traits.Traits.Count == 0)
        {
            return 0;
        }

        return Total(comp.Bonuses, stat, traits: traits.Traits) - Total(comp.Bonuses, stat);
    }

    /// <summary>
    /// The total modifier for a stat. Per type, the highest bonus and the worst penalty apply.
    /// Untyped values all stack. Weapon dice take the highest value.
    /// </summary>
    public int Total(
        EntityUid uid,
        CFBonusStat stat,
        CFBonusStat? also = null,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null,
        string? skill = null,
        int statusFloor = 0,
        int circumstanceFloor = 0,
        int itemFloor = 0)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp) || comp.Bonuses.Count == 0)
            return statusFloor + circumstanceFloor + itemFloor;

        return Total(comp.Bonuses, stat, also, traits, skill, statusFloor: statusFloor, circumstanceFloor: circumstanceFloor,
            itemFloor: itemFloor);
    }

    /// <summary>
    /// The total from spells, auras and other passing sources, leaving out what lasts: feats and equipment. An aura's
    /// bonus has no end time while the creature stands in it, so it is told apart by its source.
    /// </summary>
    public int TimedTotal(EntityUid uid, CFBonusStat stat, CFBonusStat? also = null)
    {
        return TryComp(uid, out CFBonusesComponent? comp) ? Total(comp.Bonuses, stat, also, timedOnly: true) : 0;
    }

    /// <summary>
    /// <paramref name="also"/> is a narrower stat that applies to this roll too. The two are totalled together,
    /// so a status bonus to one does not stack with a status bonus to the other.
    /// A bonus tied to a trait counts only when <paramref name="traits"/> has it, and one tied to a skill only when
    /// <paramref name="skill"/> is that skill.
    /// </summary>
    public static int Total(
        IReadOnlyList<CFActiveBonus> bonuses,
        CFBonusStat stat,
        CFBonusStat? also = null,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null,
        string? skill = null,
        bool timedOnly = false,
        int statusFloor = 0,
        int circumstanceFloor = 0,
        int itemFloor = 0)
    {
        // Plain locals per type: stackalloc/Span fails the client sandbox's IL verification.
        int status = statusFloor, statusPenalty = 0;
        int circumstance = circumstanceFloor, circumstancePenalty = 0;
        int item = itemFloor, itemPenalty = 0;
        var untyped = 0;
        var weaponDice = 0;
        foreach (var bonus in bonuses)
        {
            if (bonus.Stat != stat && bonus.Stat != also)
                continue;

            if (timedOnly && bonus.Expires == TimeSpan.MaxValue && !CFAuraSystem.IsAuraSource(bonus.Source))
                continue;

            if (bonus.Trait is { } trait && traits?.Contains(trait) != true)
                continue;

            if (bonus.Skill != null && bonus.Skill != skill)
                continue;

            if (stat == CFBonusStat.WeaponDice)
            {
                weaponDice = Math.Max(weaponDice, bonus.Value);
                continue;
            }

            switch (bonus.Type)
            {
                case CFBonusType.Status:
                    Keep(ref status, ref statusPenalty, bonus.Value);
                    break;
                case CFBonusType.Circumstance:
                    Keep(ref circumstance, ref circumstancePenalty, bonus.Value);
                    break;
                case CFBonusType.Item:
                    Keep(ref item, ref itemPenalty, bonus.Value);
                    break;
                default:
                    untyped += bonus.Value;
                    break;
            }
        }

        if (stat == CFBonusStat.WeaponDice)
            return weaponDice;

        return untyped + status + statusPenalty + circumstance + circumstancePenalty + item + itemPenalty;
    }

    /// <summary>The highest bonus and the worst penalty of one type.</summary>
    private static void Keep(ref int best, ref int worst, int value)
    {
        if (value > 0)
            best = Math.Max(best, value);
        else
            worst = Math.Min(worst, value);
    }

    /// <summary>From now on this result of a matching save is a degree better.</summary>
    public void AddSaveUpgrade(EntityUid uid, CFDefenseType? save, ProtoId<CFTraitPrototype>? trait, CFDegree from,
        bool whileShieldRaised = false, string? source = null)
    {
        EnsureComp<CFBonusesComponent>(uid).SaveUpgrades.Add(new CFSaveUpgrade
        {
            Save = save, Trait = trait, From = from, WhileShieldRaised = whileShieldRaised, Source = source,
        });
    }

    public void RemoveSaveUpgrades(EntityUid uid, string source)
    {
        if (TryComp(uid, out CFBonusesComponent? bonuses))
            bonuses.SaveUpgrades.RemoveAll(upgrade => upgrade.Source == source);
    }

    /// <summary>The save's degree after any upgrade. However many match, a result only improves once.</summary>
    public CFDegree UpgradeSave(
        EntityUid uid,
        CFDefenseType defense,
        CFDegree degree,
        HashSet<ProtoId<CFTraitPrototype>>? traits)
    {
        if (!defense.IsSave() || !TryComp(uid, out CFBonusesComponent? comp))
            return degree;

        foreach (var upgrade in comp.SaveUpgrades)
        {
            if (upgrade.From != degree || (upgrade.Save is { } save && save != defense))
                continue;

            if (upgrade.Trait is { } trait && traits?.Contains(trait) != true)
                continue;

            if (upgrade.WhileShieldRaised && !_shields.TryGetRaisedShield(uid, out _))
                continue;

            return CFDegrees.Improve(degree);
        }

        return degree;
    }

    public void GrantFortune(EntityUid uid, float seconds)
    {
        var comp = EnsureComp<CFBonusesComponent>(uid);
        var until = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        if (until > comp.FortuneUntil)
            comp.FortuneUntil = until;
    }

    public void GrantSaveFortune(EntityUid uid, float seconds)
    {
        var comp = EnsureComp<CFBonusesComponent>(uid);
        comp.SaveFortuneUntil = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
    }

    /// <summary>True once per grant: the save being rolled now is rolled twice.</summary>
    public bool TryConsumeSaveFortune(EntityUid uid)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp) || comp.SaveFortuneUntil <= _timing.CurTime)
            return false;

        comp.SaveFortuneUntil = TimeSpan.Zero;
        return true;
    }

    /// <summary>True once per grant: the attack being rolled now is rolled twice.</summary>
    public bool TryConsumeFortune(EntityUid uid)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp) || comp.FortuneUntil <= _timing.CurTime)
            return false;

        comp.FortuneUntil = TimeSpan.Zero;
        return true;
    }

    /// <summary>The next attack roll or skill check, or every one with <paramref name="lasts"/>, is rolled twice and the lower kept.</summary>
    public void GrantMisfortune(EntityUid uid, float seconds, bool lasts)
    {
        var comp = EnsureComp<CFBonusesComponent>(uid);
        comp.MisfortuneUntil = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        comp.MisfortuneLasts = lasts;
    }

    /// <summary>True when the roll being made now is rolled twice and the lower kept. Uses up a misfortune for one roll.</summary>
    public bool TryConsumeMisfortune(EntityUid uid)
    {
        if (!TryComp(uid, out CFBonusesComponent? comp) || comp.MisfortuneUntil <= _timing.CurTime)
            return false;

        if (!comp.MisfortuneLasts)
            comp.MisfortuneUntil = TimeSpan.Zero;

        return true;
    }

    /// <summary>A d20 with fortune and misfortune applied: both together cancel out.</summary>
    public int RollWithFortune(EntityUid uid, IRobustRandom random, int d20, bool fortune)
        => RollWithFortune(uid, random, d20, fortune, out _);

    public int RollWithFortune(EntityUid uid, IRobustRandom random, int d20, bool fortune, out bool altered)
    {
        var misfortune = TryConsumeMisfortune(uid);
        altered = fortune || misfortune;
        if (fortune == misfortune)
            return d20;

        var other = random.Next(1, 21);
        return fortune ? Math.Max(d20, other) : Math.Min(d20, other);
    }

    /// <summary>Quickened (4) or slowed (2) until the time runs out, then back to 3 actions.</summary>
    public void SetActionCap(EntityUid uid, int cap, float seconds)
    {
        var comp = EnsureComp<CFBonusesComponent>(uid);
        comp.ActionCap = cap;
        comp.ActionCapUntil = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        EntityManager.System<CFConditionSystem>().RefreshMaxActions(uid);
    }

    private void ExpireBonuses(TimeSpan now)
    {
        var query = EntityQueryEnumerator<CFBonusesComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var speed = Total(comp.Bonuses, CFBonusStat.Speed);
            if (comp.Bonuses.RemoveAll(b => b.Expires <= now) > 0)
            {
                Dirty(uid, comp);
                if (speed != Total(comp.Bonuses, CFBonusStat.Speed))
                    _speed.RefreshMovementSpeedModifiers(uid);
            }

            if (comp.ActionCap != 0 && comp.ActionCapUntil <= now)
            {
                comp.ActionCap = 0;
                EntityManager.System<CFConditionSystem>().RefreshMaxActions(uid);
            }
        }
    }

    #endregion

    #region Resistances and weaknesses

    public void AddResistance(EntityUid uid, ProtoId<CFDamageTypePrototype> type, int amount, bool weakness, float seconds)
    {
        if (amount <= 0)
            return;

        var comp = EnsureComp<CFResistancesComponent>(uid);
        var expires = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        foreach (var entry in comp.Entries)
        {
            // A lasting entry stays as it is, or a spell running out would take it away too.
            if (entry.DamageType != type || entry.Weakness != weakness || entry.Expires == TimeSpan.Zero)
                continue;

            entry.Amount = Math.Max(entry.Amount, amount);
            if (expires > entry.Expires)
                entry.Expires = expires;
            return;
        }

        comp.Entries.Add(new CFActiveResistance
        {
            DamageType = type,
            Amount = amount,
            Weakness = weakness,
            Expires = expires,
        });
    }

    /// <summary>Ends a weakness that has an end time, such as a battle form's, before its time is up.</summary>
    public void EndTimedWeakness(EntityUid uid, ProtoId<CFDamageTypePrototype> type)
    {
        if (TryComp(uid, out CFResistancesComponent? comp))
            comp.Entries.RemoveAll(entry => entry.Weakness && entry.DamageType == type && entry.Expires != TimeSpan.Zero);
    }

    /// <summary>A resistance from a character option. <paramref name="halfLevel"/> grows with the creature.</summary>
    public void AddPermanentResistance(EntityUid uid, ProtoId<CFDamageTypePrototype> type, int amount, bool halfLevel, bool levelWhileUnleashed = false)
    {
        if (amount <= 0 && !halfLevel)
            return;

        EnsureComp<CFResistancesComponent>(uid).Entries.Add(new CFActiveResistance
        {
            DamageType = type,
            Amount = amount,
            HalfLevel = halfLevel,
            LevelWhileUnleashed = levelWhileUnleashed,
        });
    }

    /// <summary>A lasting resistance, weakness or immunity filed under <paramref name="source"/>.</summary>
    public void AddSourcedResistance(EntityUid uid, string source, CFActiveResistance entry)
    {
        entry.Source = source;
        EnsureComp<CFResistancesComponent>(uid).Entries.Add(entry);
    }

    /// <summary>Takes away every entry filed under <paramref name="source"/>, and nothing else.</summary>
    public void RemoveResistancesFrom(EntityUid uid, string source)
    {
        if (TryComp(uid, out CFResistancesComponent? comp))
            comp.Entries.RemoveAll(entry => entry.Source == source);
    }

    /// <summary>
    /// Applies the highest weakness and the highest resistance that match the damage type.
    /// Resistance cannot take damage below 0.
    /// </summary>
    public int ModifyDamage(EntityUid target, string damageType, int damage, bool magical = false, int extraWeakness = 0, bool ghostTouch = false)
    {
        if (damage <= 0)
            return damage;

        // What has no body resists nearly everything because of it, and a ghost touch weapon finds it all the same.
        ghostTouch = ghostTouch && CompOrNull<CFTraitComponent>(target)?.HasTrait("Incorporeal") == true;

        if (EntityManager.System<CFCombatBridgeSystem>().IsObjectTarget(target))
        {
            if (damageType.ToLowerInvariant() is "bleed" or "poison" or "mental" or "spirit" or "vitality" or "void")
                return 0;
            if (EntityManager.System<CFConditionSystem>().Petrified(target))
                return damage;
        }

        var resist = SituationalResistance(target, damageType);
        var weak = extraWeakness;
        if (TryComp(target, out CFResistancesComponent? comp))
        {
            foreach (var entry in comp.Entries)
            {
                if (magical && entry.ExceptMagical && !entry.Weakness)
                    continue;

                if (entry.All)
                {
                    if (ghostTouch && !entry.Weakness)
                        continue;

                    var excepted = false;
                    foreach (var except in entry.Except)
                    {
                        excepted |= CFDamageTypes.Same(_prototypes, except, damageType);
                    }

                    if (excepted)
                        continue;
                }
                else if (entry.DamageType is not { } type || !CFDamageTypes.Same(_prototypes, type, damageType))
                {
                    continue;
                }

                var amount = ResistanceAmount(target, entry);

                if (entry.Weakness)
                    weak = Math.Max(weak, amount);
                else
                    resist = Math.Max(resist, amount);
            }
        }

        return Math.Max(0, damage + weak - resist);
    }

    public bool LightMakesStrikeMagical(EntityUid target, EntityUid attacker, EntityUid weapon)
    {
        if (CompOrNull<CFResistancesComponent>(target)?.LightVulnerability != true)
            return false;

        var lights = EntityManager.System<Lighting.CFLightSystem>();
        return lights.InMagicalLight(attacker) || weapon != attacker && lights.InMagicalLight(weapon);
    }

    /// <summary>1 + half the creature's level, against physical damage, for a Guardian in medium or heavy armor.</summary>
    private int SituationalResistance(EntityUid target, string damageType)
    {
        var resist = Math.Max(GuardianArmorResistance(target, damageType), _inventor.Resistance(target, damageType));
        return Math.Max(resist, _water.Resistance(target, damageType));
    }

    private int GuardianArmorResistance(EntityUid target, string damageType)
    {
        if (CompOrNull<CFCombatOptionsComponent>(target)?.GuardianArmor != true
            || !_armor.TryGetWornArmor(target, out var armor)
            || armor.Comp.Category is not (CFArmorCategory.Medium or CFArmorCategory.Heavy)
            || !CFDamageTypes.Same(_prototypes, CFDamageTypes.Bludgeoning, damageType)
            && !CFDamageTypes.Same(_prototypes, "Piercing", damageType)
            && !CFDamageTypes.Same(_prototypes, "Slashing", damageType))
        {
            return 0;
        }

        return 1 + (CompOrNull<CFCombatantComponent>(target)?.Level ?? 1) / 2;
    }

    private void ExpireResistances(TimeSpan now)
    {
        var query = EntityQueryEnumerator<CFResistancesComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            comp.Entries.RemoveAll(e => e.Expires != TimeSpan.Zero && e.Expires <= now);
        }
    }

    #endregion

    #region Persistent damage

    public float PersistentAverage(EntityUid uid, ProtoId<CFDamageTypePrototype> type)
    {
        if (TryComp(uid, out CFPersistentDamageComponent? comp))
        {
            foreach (var entry in comp.Entries)
            {
                if (entry.DamageType == type)
                    return entry.Dice * (entry.Die + 1) / 2f + entry.Flat;
            }
        }
        return 0f;
    }

    public bool HasPersistent(EntityUid uid, ProtoId<CFDamageTypePrototype> type)
    {
        return TryComp(uid, out CFPersistentDamageComponent? comp)
            && comp.Entries.Exists(entry => entry.DamageType == type);
    }

    /// <summary>
    /// Persistent damage of a type the creature already has is not added twice. The larger one stays.
    /// </summary>
    public void AddPersistent(EntityUid uid, ProtoId<CFDamageTypePrototype> type, int dice, int die, int flat, EntityUid? source)
    {
        if (dice <= 0 && flat <= 0)
            return;

        uid = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>().Real(uid);
        var comp = EnsureComp<CFPersistentDamageComponent>(uid);
        if (comp.Entries.Count == 0)
            comp.NextTick = _timing.CurTime + Round;

        var average = dice * (die + 1) / 2f + flat;
        foreach (var entry in comp.Entries)
        {
            if (entry.DamageType != type)
                continue;

            if (average > entry.Dice * (entry.Die + 1) / 2f + entry.Flat)
            {
                entry.Dice = dice;
                entry.Die = die;
                entry.Flat = flat;
                entry.Source = source;
            }

            return;
        }

        comp.Entries.Add(new CFActivePersistentDamage
        {
            DamageType = type,
            Dice = dice,
            Die = die,
            Flat = flat,
            Source = source,
        });
    }

    /// <summary>
    /// An extra flat check to end persistent damage of one type, as help from someone gives. True if it ended.
    /// </summary>
    public bool TryRecoverPersistent(EntityUid uid, ProtoId<CFDamageTypePrototype> type, int dc, int? d20 = null)
    {
        if (!TryComp(uid, out CFPersistentDamageComponent? comp))
            return false;

        var index = comp.Entries.FindIndex(entry => entry.DamageType == type);
        if (index < 0 || (d20 ?? _random.Next(1, 21)) < dc)
            return false;

        comp.Entries.RemoveAt(index);
        if (comp.Entries.Count == 0)
            RemCompDeferred<CFPersistentDamageComponent>(uid);

        return true;
    }

    private void TickPersistent(TimeSpan now, float frameTime)
    {
        var query = EntityQueryEnumerator<CFPersistentDamageComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (EntityManager.System<CFConditionSystem>().Petrified(uid))
            {
                comp.NextTick += TimeSpan.FromSeconds(frameTime);
                continue;
            }

            if (comp.NextTick > now)
                continue;

            comp.NextTick = now + Round;
            for (var i = comp.Entries.Count - 1; i >= 0; i--)
            {
                var entry = comp.Entries[i];
                var amount = CFEffectSystem.Roll(_random, entry.Dice, entry.Die, entry.Flat, critical: false);
                var source = entry.Source is { } who && Exists(who) ? who : uid;
                if (TryComp(uid, out Content.Shared.CF.Items.CFPersistentWardComponent? ward))
                {
                    amount -= ward.Amount;
                    if (amount <= 0)
                    {
                        comp.Entries.RemoveAt(i);
                        continue;
                    }
                }

                _effects.DealDamage(source, uid, amount, entry.DamageType, critical: false, persistent: true);

                var dc = PersistentFlatCheckDc;
                var easier = CompOrNull<CFCombatOptionsComponent>(uid);
                if (entry.DamageType.Id == "Fire" && easier is { PersistentFireDc: > 0 })
                    dc = easier.PersistentFireDc;
                else if (entry.DamageType.Id == "Bleed" && easier is { PersistentBleedDc: > 0 })
                    dc = easier.PersistentBleedDc;

                if (entry.DamageType.Id is "Fire" or "Acid" && TryComp(uid, out CFQuenchingComponent? quenching))
                    dc = Math.Min(dc, quenching.Dc);

                if (_rolls.RollCheck(uid, "cf-log-flat-persistent", 0, dc).IsSuccess())
                    comp.Entries.RemoveAt(i);
            }

            if (comp.Entries.Count == 0)
                RemCompDeferred<CFPersistentDamageComponent>(uid);
        }
    }

    #endregion
}
