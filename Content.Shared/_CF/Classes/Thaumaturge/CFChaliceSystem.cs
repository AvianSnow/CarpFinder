using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

[RegisterComponent]
public sealed partial class CFChaliceAdeptComponent : Component
{
    /// <summary>A qualifying injury witnessed by this adept, keyed by the injured creature.</summary>
    public Dictionary<EntityUid, TimeSpan> Injuries = new();
}

[RegisterComponent]
public sealed partial class CFChaliceUseComponent : Component
{
    public TimeSpan ReadyAt;
}

public sealed partial class CFChaliceEffect : CFEffect
{
    [DataField]
    public bool Drain;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFChaliceSystem>().Drink(args.User, target, args.Source, Drain);
    }
}

/// <summary>Both ways of drinking share the round's use. Draining also has its own ten-minute cooldown.</summary>
public sealed partial class CFChaliceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFTemporaryHpSystem _temp = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFCombatantComponent> ent, ref CFDamagedEvent args)
    {
        if (args.Amount <= 0)
            return;

        var bleed = args.Persistent && args.DamageType == "Bleed";
        if (!bleed && !(args.CriticalHit && args.DamageType is "Piercing" or "Slashing"
                       && _factions.CanHarm(args.Source, ent)))
            return;

        var now = _timing.CurTime;
        var center = Transform(ent).Coordinates;
        foreach (var adept in _lookup.GetEntitiesInRange<CFChaliceAdeptComponent>(center, 30f / CFMelee.FeetPerTile))
        {
            if (adept.Owner != ent.Owner && _factions.CanHarm(adept.Owner, ent))
                continue;

            var injuries = adept.Comp.Injuries;
            foreach (var (patient, expires) in injuries)
            {
                if (expires <= now || TerminatingOrDeleted(patient))
                    injuries.Remove(patient);
            }

            // The triggering round and the next, at six seconds per round.
            injuries[ent.Owner] = now + TimeSpan.FromSeconds(12);
        }
    }

    public bool Ready(EntityUid user)
    {
        return !TryComp(user, out CFChaliceUseComponent? use) || use.ReadyAt <= _timing.CurTime;
    }

    public void Drink(EntityUid user, EntityUid target, EntityUid source, bool drain)
    {
        if (!Ready(user) || !TryComp(user, out CFCombatantComponent? combat))
            return;

        var now = _timing.CurTime;
        var enhanced = TryComp(user, out CFChaliceAdeptComponent? adept)
                       && adept.Injuries.TryGetValue(target, out var expires) && expires > now;
        EnsureComp<CFChaliceUseComponent>(user).ReadyAt = now + TimeSpan.FromSeconds(6);

        if (drain)
        {
            _effects.Heal(user, target, (enhanced ? 5 : 3) * combat.Level);
            return;
        }

        _temp.Grant(target, Math.Max(3, (enhanced ? 2 : 1) * combat.Level), 6f, $"effect:{source}");
    }
}
