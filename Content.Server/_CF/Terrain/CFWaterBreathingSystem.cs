using Content.Server.Body.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Terrain;
using Content.Shared.Chat;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Terrain;

/// <summary>Combatants use one breath clock whether they have stock lungs or not.
/// Leave the normal atmosphere alone so an empty breath does not also inflict stock damage.</summary>
public sealed partial class CFWaterBreathingSystem : EntitySystem
{
    private static readonly EntProtoId Drowning = "CFStatusDrowning";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSpellshapeSystem _shapes = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SleepingSystem _sleep = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    [SubscribeLocalEvent(after: [typeof(InternalsSystem)])]
    private void OnInhale(Entity<CFTerrainWalkerComponent> ent, ref InhaleLocationEvent args)
    {
        if (args.Gas != null && _respirator.CanMetabolizeInhaledAir((ent.Owner, args.Respirator), args.Gas))
            ent.Comp.SuppliedUntil = _timing.CurTime + args.Respirator.AdjustedUpdateInterval + TimeSpan.FromSeconds(0.5);
    }

    [SubscribeLocalEvent]
    private void OnSpoke(Entity<CFTerrainWalkerComponent> ent, ref EntitySpokeEvent args)
    {
        _water.SpendBreath(ent, speaking: true);
    }

    [SubscribeLocalEvent]
    private void OnCast(Entity<CFTerrainWalkerComponent> ent, ref CFSpellCastEvent args)
    {
        var subtle = _shapes.IsSubtle(ent);
        _water.SpendBreath(ent, exertion: subtle, speaking: !subtle);
    }

    [SubscribeLocalEvent]
    private void OnDamaged(Entity<CFTerrainWalkerComponent> ent, ref CFDamagedEvent args)
    {
        if (args.CriticalHit)
            _water.SpendBreath(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFTerrainWalkerComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out var walker, out var combat))
        {
            if (walker.Water != CFWaterState.Submerged || !_water.NeedsAir(uid, walker) || _mobs.IsDead(uid))
            {
                if (walker.NextDrowningSave != default || walker.WakeOnSurfacing)
                    Recover(uid, walker, combat);
                walker.AirUntil = default;
                continue;
            }

            if (walker.AirUntil == default)
                _water.Refill(uid, walker);
            if (now < walker.AirUntil)
                continue;

            if (walker.NextDrowningSave == default)
            {
                walker.NextDrowningSave = now + CFBonusSystem.Round;
                walker.WakeOnSurfacing = !HasComp<SleepingComponent>(uid);
                _status.TryAddStatusEffectDuration(uid, Drowning, null);
                _popup.PopupEntity(Loc.GetString("cf-water-drowning"), uid, uid, PopupType.LargeCaution);
            }

            if (now < walker.NextDrowningSave)
                continue;

            walker.NextDrowningSave = now + CFBonusSystem.Round;
            var dc = 20 + 5 * walker.DrowningSaves;
            walker.DrowningSaves++;
            _popup.PopupEntity(Loc.GetString("cf-water-save", ("dc", dc)), uid, uid, PopupType.MediumCaution);
            var degree = _conditions.RollDefense(uid, CFDefenseType.Fortitude, dc, out _);
            if (degree == CFDegree.CriticalFailure)
                _dying.Kill(uid);
            else if (degree == CFDegree.Failure)
                _effects.DealDamage(uid, uid, _effects.Roll(walker.DrowningSaves, 10, 0), CFDamageTypes.Untyped, critical: false);
        }
    }

    private void Recover(EntityUid uid, CFTerrainWalkerComponent walker, CFCombatantComponent combat)
    {
        if (walker.NextDrowningSave != default)
        {
            walker.NextDrowningSave = default;
            walker.DrowningSaves = 0;
            _status.TryRemoveStatusEffect(uid, Drowning);
        }

        // Removal queues deletion. Wait until the drowning status is gone, then respect other forced sleep.
        if (!walker.WakeOnSurfacing || _status.HasStatusEffect(uid, Drowning))
            return;

        walker.WakeOnSurfacing = false;
        if (!_dying.IsDown(combat) && _mobs.IsAlive(uid))
            _sleep.TryWaking(uid);
    }
}
