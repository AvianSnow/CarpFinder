using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFFreezingBloodComponent : Component;

/// <summary>
/// The young white dragon's Freezing Blood. Its Frightful Presence is an effect of its <c>CFAura</c>, in its prototype.
/// </summary>
public sealed partial class CFWhiteDragonSystem : EntitySystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFFreezingBloodComponent> ent, ref CFDamagedEvent args)
    {
        var attacker = args.Source;
        if (args.Amount <= 0 || args.Persistent || args.DamageType is not ("Slashing" or "Piercing")
            || attacker == ent.Owner || TerminatingOrDeleted(attacker) || !_mobs.IsAlive(attacker)
            || CompOrNull<CFCombatantComponent>(ent)?.CurrentHp is not > 0
            || !TryComp(attacker, out CFCombatantComponent? combat) || !_factions.CanHarm(ent, attacker)
            || _conditions.CannotActHostile(ent) || _conditions.IsConfused(ent)
            || !_sizes.InReach(ent, attacker) || !_interaction.InRangeUnobstructed(ent.Owner, attacker, _sizes.ReachTo(ent, attacker))
            || !TryComp(ent, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted))
            return;

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(ent.Owner, options);
        var before = combat.CurrentHp;
        _effects.DealDamage(ent, attacker, _effects.Roll(1, 6, 0), "Cold", critical: false, magical: true);
        _popup.PopupEntity(Loc.GetString("cf-white-dragon-freezing-blood"), ent);
        if (combat.CurrentHp < before && _mobs.IsAlive(attacker))
            _conditions.ApplyCondition(attacker, CFConditionKind.Slowed, 1, 6f, ent, 0);
    }
}
