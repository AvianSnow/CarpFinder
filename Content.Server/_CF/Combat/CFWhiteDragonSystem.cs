using System.Numerics;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

[RegisterComponent]
public sealed partial class CFFreezingBloodComponent : Component;

[RegisterComponent]
public sealed partial class CFFrightfulPresenceComponent : Component
{
    [DataField(required: true)] public int Feet;
    [DataField(required: true)] public int Dc;
    public readonly Dictionary<EntityUid, TimeSpan> Immunity = new();
    public readonly HashSet<EntityUid> Inside = new();
}

public sealed partial class CFWhiteDragonSystem : EntitySystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly HashSet<ProtoId<CFTraitPrototype>> Fear = new() { "Mental", "Emotion", "Fear" };
    private readonly HashSet<EntityUid> _present = new();
    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        var query = EntityQueryEnumerator<CFFrightfulPresenceComponent>();
        while (query.MoveNext(out var uid, out var aura))
            CheckPresence(uid, aura);
    }

    public void CheckPresence(EntityUid uid, CFFrightfulPresenceComponent aura)
    {
        if (!_mobs.IsAlive(uid))
        {
            aura.Inside.Clear();
            return;
        }

        _present.Clear();
        var origin = _transform.GetMapCoordinates(uid);
        var range = aura.Feet / CFMelee.FeetPerTile;
        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(origin, range))
        {
            if (other == uid || !_mobs.IsAlive(other) || !_factions.CanHarm(uid, other)
                || Vector2.DistanceSquared(origin.Position, _transform.GetWorldPosition(other)) > range * range
                || _stealth.Detection(uid, other) == CFDetection.Undetected
                || !_interaction.InRangeUnobstructed(uid, other, range))
                continue;

            _present.Add(other);
            if (!aura.Inside.Add(other) || aura.Immunity.GetValueOrDefault(other) > _timing.CurTime
                || _conditions.IsImmuneToTraits(other, Fear) || _conditions.IsImmune(other, CFConditionKind.Frightened))
                continue;

            aura.Immunity[other] = _timing.CurTime + TimeSpan.FromMinutes(1);
            var degree = _conditions.RollDefense(other, CFDefenseType.Will, aura.Dc, out _, Fear, uid);
            var value = degree switch
            {
                CFDegree.CriticalFailure => 4,
                CFDegree.Failure => 2,
                CFDegree.Success => 1,
                _ => 0,
            };
            if (value > 0)
                _conditions.ApplyFrightened(other, value);
        }

        aura.Inside.IntersectWith(_present);
        foreach (var (target, expiry) in aura.Immunity)
        {
            if (expiry <= _timing.CurTime)
                aura.Immunity.Remove(target);
        }
    }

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
