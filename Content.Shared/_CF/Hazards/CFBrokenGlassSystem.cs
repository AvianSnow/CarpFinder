using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Hazards;

/// <summary>
/// Broken glass that trips whoever lingers on it. Stock's step trigger fired the moment a creature came near a
/// broken window, with no save: it measures whole-entity bounds, which take in the 2.5 tile flanking sensor.
/// Here only real contact counts, and the creature rolls Reflex after <see cref="CFBrokenGlassComponent.TouchTime"/>.
/// </summary>
public sealed partial class CFBrokenGlassSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;

    private readonly List<EntityUid> _due = new();

    [SubscribeLocalEvent]
    private void OnStartCollide(Entity<CFBrokenGlassComponent> ent, ref StartCollideEvent args)
    {
        if (!_net.IsServer || !args.OtherFixture.Hard || !HasComp<CFCombatantComponent>(args.OtherEntity))
            return;

        var other = args.OtherEntity;
        ent.Comp.Contacts[other] = ent.Comp.Contacts.GetValueOrDefault(other) + 1;
        if (!ent.Comp.NextRoll.ContainsKey(other))
            ent.Comp.NextRoll[other] = _timing.CurTime + ent.Comp.TouchTime;
    }

    [SubscribeLocalEvent]
    private void OnEndCollide(Entity<CFBrokenGlassComponent> ent, ref EndCollideEvent args)
    {
        if (!_net.IsServer || !args.OtherFixture.Hard)
            return;

        var other = args.OtherEntity;
        if (!ent.Comp.Contacts.TryGetValue(other, out var count))
            return;

        if (count > 1)
        {
            ent.Comp.Contacts[other] = count - 1;
            return;
        }

        ent.Comp.Contacts.Remove(other);
        ent.Comp.NextRoll.Remove(other);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFBrokenGlassComponent>();
        while (query.MoveNext(out var uid, out var glass))
        {
            if (glass.NextRoll.Count == 0)
                continue;

            _due.Clear();
            foreach (var (creature, at) in glass.NextRoll)
            {
                if (now >= at)
                    _due.Add(creature);
            }

            foreach (var creature in _due)
            {
                if (TerminatingOrDeleted(creature))
                {
                    glass.Contacts.Remove(creature);
                    glass.NextRoll.Remove(creature);
                    continue;
                }

                glass.NextRoll[creature] = now + glass.TouchTime;
                Roll((uid, glass), creature);
            }
        }
    }

    /// <summary>Reflex against the glass: prone on a failure, and cut as well on a critical failure.</summary>
    public CFDegree Roll(Entity<CFBrokenGlassComponent> glass, EntityUid creature)
    {
        var degree = _conditions.RollDefense(creature, CFDefenseType.Reflex, glass.Comp.Dc, out var total);
        if (degree.IsSuccess())
        {
            _popup.PopupEntity(
                Loc.GetString("cf-broken-glass-footing", ("total", total), ("dc", glass.Comp.Dc)),
                creature,
                creature);
            return degree;
        }

        var name = Identity.Entity(creature, EntityManager);
        var critical = degree == CFDegree.CriticalFailure;
        _popup.PopupEntity(
            Loc.GetString(critical ? "cf-broken-glass-cut" : "cf-broken-glass-trip", ("total", total), ("dc", glass.Comp.Dc)),
            Loc.GetString("cf-broken-glass-trip-others", ("name", name)),
            creature,
            creature,
            PopupType.MediumCaution);
        _audio.PlayPvs(glass.Comp.FallSound, creature);
        _conditions.ApplyCondition(creature, CFConditionKind.Prone, 1, 1f, glass, glass.Comp.Dc);

        if (critical && glass.Comp.CriticalDamage > 0)
            _effects.DealDamage(glass, creature, glass.Comp.CriticalDamage, glass.Comp.DamageType, false);

        return degree;
    }
}
