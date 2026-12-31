using Content.Shared.CF.Checks;
using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.RollLog;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>
/// The conditions and passing bonuses in a roll, for the chat's Log. Each method follows the one that works out the
/// number: change both together. Nothing here is spent or changed.
/// </summary>
public sealed partial class CFConditionSystem
{
    private static readonly HashSet<ProtoId<CFTraitPrototype>> NoTraits = new();

    public void AddFactor(List<CFRollFactor> factors, string label, int value, bool onDc = false)
    {
        if (value != 0)
            factors.Add(new CFRollFactor(Loc.GetString(label), value, onDc));
    }

    /// <summary>As <see cref="DefenseModifier"/>, for a save or Perception that is rolled, or that sets a DC.</summary>
    private void AddDefenseFactors(List<CFRollFactor> factors, EntityUid uid, CFDefenseType defense,
        HashSet<ProtoId<CFTraitPrototype>>? traits = null, int circumstanceFloor = 0, int statusFloor = 0, bool onDc = false)
    {
        CFBonusStat? also = defense switch
        {
            CFDefenseType.Fortitude => CFBonusStat.Fortitude,
            CFDefenseType.Reflex => CFBonusStat.Reflex,
            CFDefenseType.Will => CFBonusStat.Will,
            _ => null,
        };
        var stat = defense == CFDefenseType.Perception ? CFBonusStat.Perception : CFBonusStat.Saves;
        var formation = defense.IsSave() && HasComp<CFHobgoblinFormationComponent>(uid)
            ? EntityManager.System<CFWarbandSystem>().Formation(uid) : 0;
        var shield = defense.IsSave() && traits?.Contains("Magical") == true && _shields.TryGetRaisedAdeptShield(uid, out _)
            ? _shields.RaisedBonus(uid) : 0;
        circumstanceFloor = Math.Max(circumstanceFloor, formation);
        statusFloor = Math.Max(statusFloor, shield);

        // What the floors add over the bonuses the creature has anyway.
        var plain = _bonuses.Total(uid, stat, also, traits);
        AddFactor(factors, "cf-factor-protection", _bonuses.Total(uid, stat, also, traits, circumstanceFloor: circumstanceFloor) - plain, onDc);
        AddFactor(factors, shield > 0 ? "cf-factor-shield" : "cf-factor-protection",
            _bonuses.Total(uid, stat, also, traits, statusFloor: statusFloor) - plain, onDc);
        _bonuses.AddFactors(factors, uid, stat, also, traits, onDc: onDc,
            statusFloor: _bonuses.Total(uid, stat, also, traits, statusFloor: statusFloor) > plain ? statusFloor : 0,
            circumstanceFloor: _bonuses.Total(uid, stat, also, traits, circumstanceFloor: circumstanceFloor) > plain ? circumstanceFloor : 0);

        var (own, label) = defense switch
        {
            CFDefenseType.Reflex => (Clumsy(uid), "cf-hud-status-clumsy"),
            CFDefenseType.Fortitude => (Value(uid, CFConditionKind.Drained), "cf-hud-status-drained"),
            _ => (Stupefied(uid), "cf-hud-status-stupefied"),
        };
        var (extra, extraLabel) = defense != CFDefenseType.Perception
            ? (Value(uid, CFConditionKind.Fatigued) > 0 ? 1 : 0, "cf-hud-status-fatigued")
            : Value(uid, CFConditionKind.Deafened) > 0
                ? (2, "cf-hud-status-deafened")
                : (Value(uid, CFConditionKind.Fascinated) > 0 ? 2 : 0, "cf-hud-status-fascinated");
        AddFactor(factors, own >= extra ? label : extraLabel, -Math.Max(own, extra), onDc);
        AddFactor(factors, "cf-hud-status-frightened", -Frightened(uid), onDc);
    }

    /// <summary>As <see cref="SkillCheckModifier"/>. Aid is spent by the roll, so its caller adds it.</summary>
    private void AddSkillFactors(List<CFRollFactor> factors, EntityUid user, string skill, CFAbility ability,
        CFBonusStat? also = null, int circumstanceFloor = 0)
    {
        _bonuses.AddFactors(factors, user, CFBonusStat.SkillChecks, also, skill: skill, circumstanceFloor: circumstanceFloor);
        AddFactor(factors, "cf-hud-status-fascinated", Value(user, CFConditionKind.Fascinated) > 0 ? -2 : 0);
        AddFactor(factors, "cf-hud-status-frightened", -Frightened(user));
        if (ability == CFAbility.Strength)
            AddFactor(factors, "cf-hud-status-enfeebled", -Value(user, CFConditionKind.Enfeebled));
        if (ability == CFAbility.Dexterity)
            AddFactor(factors, "cf-hud-status-clumsy", -Clumsy(user));
    }

    /// <summary>As <see cref="ArmorClassModifier"/>, with what only counts against this attacker.</summary>
    public void AddArmorFactors(List<CFRollFactor> factors, EntityUid uid, EntityUid attacker)
    {
        var shield = _shields.RaisedBonus(uid);
        var formation = shield == 0 && HasComp<CFHobgoblinFormationComponent>(uid)
            ? EntityManager.System<CFWarbandSystem>().Formation(uid) : 0;
        AddFactor(factors, "cf-factor-shield", shield, onDc: true);
        _bonuses.AddFactors(factors, uid, CFBonusStat.ArmorClass, traits: CompOrNull<CFTraitComponent>(attacker)?.Traits ?? NoTraits,
            onDc: true, circumstanceFloor: formation);
        AddFactor(factors, "cf-hud-status-frightened", -Frightened(uid), onDc: true);

        var clumsy = Clumsy(uid);
        var fatigued = Value(uid, CFConditionKind.Fatigued) > 0 ? 1 : 0;
        AddFactor(factors, clumsy >= fatigued ? "cf-hud-status-clumsy" : "cf-hud-status-fatigued", -Math.Max(clumsy, fatigued), onDc: true);
    }

    /// <summary>What an attack roll takes from the attacker's side, Strike or spell. <paramref name="itemFloor"/> is the weapon's potency.</summary>
    public void AddAttackFactors(List<CFRollFactor> factors, EntityUid user, EntityUid target, bool ranged, int terrainPenalty = 0,
        EntityUid? item = null, int itemFloor = 0)
    {
        AddFactor(factors, "cf-hud-status-frightened", -Frightened(user));
        var penalty = CircumstanceAttackPenalty(user, target, ranged, terrainPenalty, item);
        AddFactor(factors,
            IsProne(user) ? "cf-hud-status-prone"
            : terrainPenalty < 0 ? "cf-factor-water"
            : GripPenalty(user, item) < 0 ? "cf-factor-grip"
            : ranged && _censers.InSmoke(target) ? "cf-factor-smoke"
            : "cf-factor-penalty-circumstance", penalty);
        _bonuses.AddFactors(factors, user, CFBonusStat.AttackRoll, traits: CompOrNull<CFTraitComponent>(target)?.Traits ?? NoTraits,
            itemFloor: itemFloor);
    }

    /// <summary>What <see cref="TakeGuidance"/> would give.</summary>
    public int Guidance(EntityUid target, EntityUid attacker)
    {
        return TryComp(target, out CFConditionComponent? cond) && cond.GuidedBy != attacker && _timing.CurTime < cond.GuidedUntil
            ? cond.GuidedBonus
            : 0;
    }
}
