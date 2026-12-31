using Content.Shared.CF.Effects;
using Content.Shared.CF.RollLog;

namespace Content.Shared.CF.Combat;

/// <summary>
/// What passing bonuses and penalties are in a Strike, for the chat's Log. Each method follows the one that works out
/// the number: change both together. Nothing here is spent or changed.
/// </summary>
public sealed partial class CFStrikeSystem
{
    /// <summary>As <see cref="StandingAttackBonus"/>. Called before it, because it spends Guiding Shot.</summary>
    private void AddStandingFactors(List<CFRollFactor> factors, EntityUid user, EntityUid target, CFStrikeWeaponStats weapon)
    {
        var type = weapon.Traits.Versatile.Count == 0 ? weapon.DamageType : ChooseDamageType(target, weapon);
        var water = _water.AttackPenalty(user, target, type, weapon.Ranged, weapon.Traits.Unarmed);
        var potency = weapon.Traits.Unarmed ? Math.Max(weapon.Potency, _bonuses.Total(user, CFBonusStat.UnarmedPotency)) : weapon.Potency;
        _conditions.AddAttackFactors(factors, user, target, weapon.Ranged, water, weapon.Item, potency);
        _conditions.AddFactor(factors, "cf-factor-guiding-shot", _conditions.Guidance(target, user));
        if (!weapon.Ranged)
        {
            _conditions.AddFactor(factors, "cf-hud-status-enfeebled", -_conditions.Value(user, CFConditionKind.Enfeebled));
            return;
        }

        _conditions.AddFactor(factors, "cf-hud-status-clumsy", -_conditions.Clumsy(user));
        _bonuses.AddFactors(factors, user, CFBonusStat.RangedAttackRoll);
    }

    /// <summary>As <see cref="ArmorClassAgainst"/>. Called before it, because it spends a ward.</summary>
    private void AddArmorFactors(List<CFRollFactor> factors, EntityUid user, EntityUid target, bool melee, bool unseen,
        bool isObject, bool alreadyDown, bool ignoreLesserCover)
    {
        var cover = alreadyDown ? 0 : _cover.AcBonus(target, user, !melee, ignoreLesserCover);
        _conditions.AddFactor(factors, "cf-factor-cover", cover, onDc: true);
        if (_conditions.Petrified(target))
            return;

        if (alreadyDown)
        {
            _conditions.AddFactor(factors, "cf-factor-down", -DownedAcPenalty, onDc: true);
        }
        else if (!isObject && _conditions.IsProne(target))
        {
            _conditions.AddFactor(factors, "cf-hud-status-prone",
                EntityManager.System<CFWoodlandMonsterSystem>().Flipped(target) ? -4 : -CFFlanking.OffGuardAcPenalty, onDc: true);
        }
        else if (!isObject && IsOffGuardForStrike(user, target, melee, unseen))
        {
            var flanked = melee && _flanking.IsOffGuardTo(target, user) && !DeniesFlanking(user, target);
            _conditions.AddFactor(factors, flanked ? "cf-factor-flanking" : unseen ? "cf-factor-unseen" : "cf-hud-status-off-guard",
                -CFFlanking.OffGuardAcPenalty, onDc: true);
        }

        var outwit = OutwitBonus(user, target);
        _conditions.AddFactor(factors, "cf-factor-protection", outwit + _bonuses.TakeArmorWard(target, user, cover + outwit, consume: false), onDc: true);
        _conditions.AddArmorFactors(factors, target, user);
    }
}
