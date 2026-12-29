using Content.Shared.CF.Checks;
using Content.Shared.CF.Items;
using Content.Shared.CF.Spells;

namespace Content.Shared.CF.Effects;

public sealed partial class CFEffectSystem
{
    [Dependency] private CFBackfireSystem _backfire = default!;

    /// <summary>
    /// The circumstance bonus a creature's gear gives it on this one save against a spell: a raised Spellguard Shield when
    /// the spell is aimed at it, a Backfire Mantle when it comes from its own side. The better of the two.
    /// </summary>
    public int GearSaveBonus(EntityUid source, EntityUid user, EntityUid target, CFDefenseType defense, bool area)
    {
        if (!defense.IsSave() || !HasComp<CFSpellComponent>(source))
            return 0;

        var bonus = 0;
        if (!area && user != target && _shields.TryGetRaisedShield(target, out var shield) && shield.Comp.GuardsSpells)
            bonus = _shields.RaisedBonus(target);

        return defense == CFDefenseType.Reflex ? Math.Max(bonus, _backfire.SaveBonus(target, user)) : bonus;
    }
}
