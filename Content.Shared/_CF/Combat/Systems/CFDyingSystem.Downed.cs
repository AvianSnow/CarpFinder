using Content.Shared.CF.Party;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;

namespace Content.Shared.CF.Combat;

public sealed partial class CFDyingSystem
{
    /// <summary>How long a player character can be critical before it dies, whatever its recovery checks say.</summary>
    public const float MaxDownedSeconds = 300f;

    /// <summary>How long nonlethal damage keeps a player character unconscious. Our number, not the rules'.</summary>
    public const float NonlethalSeconds = 60f;

    /// <summary>Every critical player character is on its way out of it: rolling, waking or, in the end, dead.</summary>
    private void UpdateDowned(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFPlayerCharacterComponent, CFCombatantComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var combatant, out var mob))
        {
            if (mob.CurrentState != MobState.Critical)
            {
                if (HasComp<CFDownedComponent>(uid))
                    RemCompDeferred<CFDownedComponent>(uid);

                continue;
            }

            if (!EnsureComp<CFDownedComponent>(uid, out var downed))
                downed.Since = now;

            if (_conditions.Petrified(uid))
            {
                downed.Since += TimeSpan.FromSeconds(frameTime);
                continue;
            }

            var seconds = (now - downed.Since).TotalSeconds;
            if (seconds >= MaxDownedSeconds)
            {
                // Something may still save it at the last moment. If that leaves it critical, the time starts again.
                if (!Die(uid, combatant, null))
                    downed.Since = now;

                continue;
            }

            if (combatant.Dying > 0)
            {
                downed.Nonlethal = false;
                if (!HasComp<CFDyingTrackerComponent>(uid))
                    SetDying(uid, combatant, combatant.Dying, null, knockedOut: true);

                continue;
            }

            if (downed.Nonlethal)
            {
                if (seconds < NonlethalSeconds)
                    continue;

                ReviveAtOneHitPoint(uid, combatant, gainWounded: false);
                PopupPvs(Loc.GetString("cf-combat-dying-healed"), uid, PopupType.Medium);
                continue;
            }

            if (seconds < CFDyingTrackerComponent.RecoveryIntervalSeconds)
                continue;

            // Critical, not dying and not knocked out: no rule leads here, and nothing would ever end it.
            Log.Warning($"{ToPrettyString(uid)} was critical with {combatant.CurrentHp} Hit Points and no dying value.");
            if (combatant.CurrentHp > 0)
                EnsureConsciousSs14(uid, null);
            else
                ApplyDamageWhileDown(uid, combatant, criticalHit: false);
        }
    }
}
