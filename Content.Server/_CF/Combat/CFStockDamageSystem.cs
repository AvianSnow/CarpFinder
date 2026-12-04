using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Effects;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Combat;

/// <summary>
/// Turns stock damage and stock healing on a creature into CF damage and healing. Stock fire, lava, cold, pressure,
/// suffocation, explosions and reagents write to the SS14 damage bar, which is only a mirror of CF HP, so without this
/// a creature dies with full hit points and no resistance counts. Stock still owns what causes the damage.
/// </summary>
public sealed partial class CFStockDamageSystem : EntitySystem
{
    /// <summary>
    /// How much stock damage one hit point is. Our choice, first made for fire: a mob takes 1.5 Heat a second per fire
    /// stack, so 2 stacks is about the 1d6 of a persistent fire effect each round. It is fixed, not a share of the
    /// creature's hit points, because a PF2e hazard hurts everyone the same.
    /// </summary>
    public const float StockPerHp = 5f;

    /// <summary>
    /// What a stock body takes for being down: it cannot breathe while critical, and it bleeds. A creature at 0 HP is
    /// dying by the CF rules, and these must not add to that. Healing of them is the body's own, and is no healing here.
    /// </summary>
    private static readonly HashSet<string> BodyTypes = new() { "Asphyxiation", "Bloodloss" };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFDyingSystem _dying = default!;

    /// <summary>
    /// This event and not <c>DamageModifyEvent</c>, because body heat and suffocation ignore resistances and skip that
    /// one. Every change is cancelled, so the bar stays a mirror of CF HP: a Strike or a spell never comes this way,
    /// because CF resolves those itself, and the mirror is written with <c>SetDamage</c>, which raises nothing.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnBeforeDamage(Entity<CFCombatantComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !HasComp<MobStateComponent>(ent))
            return;

        args.Cancelled = true;
        if (_mobState.IsDead(ent))
            return;

        var down = _dying.IsDown(ent.Comp);
        CFStockDamageComponent? stock = null;
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            if (amount == 0 || BodyTypes.Contains(type) && (down || amount < 0))
                continue;

            // Stock healing has nothing to mend on a creature with every hit point.
            if (amount < 0 && ent.Comp.CurrentHp >= ent.Comp.MaxHp)
                continue;

            stock ??= Ensure(ent);
            stock.Fresh = true;
            if (amount < 0)
            {
                stock.Healing -= amount.Float();
                continue;
            }

            var cfType = CFDamageTypes.FromStock(_prototypes, type);
            stock.Pending[cfType] = stock.Pending.GetValueOrDefault(cfType) + amount.Float();
        }
    }

    private CFStockDamageComponent Ensure(EntityUid uid)
    {
        if (TryComp(uid, out CFStockDamageComponent? stock))
            return stock;

        stock = AddComp<CFStockDamageComponent>(uid);
        stock.NextTick = _timing.CurTime + CFBonusSystem.Round;
        return stock;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFStockDamageComponent>();
        while (query.MoveNext(out var uid, out var stock))
        {
            if (now < stock.NextTick)
                continue;

            stock.NextTick = now + CFBonusSystem.Round;

            // A round with nothing new: what is left was too little to count, and is dropped.
            if (!stock.Fresh || _mobState.IsDead(uid))
            {
                RemCompDeferred<CFStockDamageComponent>(uid);
                continue;
            }

            stock.Fresh = false;

            // Once a round, as persistent damage is, so a downed creature gains dying once and not every second.
            var types = new List<string>(stock.Pending.Keys);
            foreach (var type in types)
            {
                var damage = (int) (stock.Pending[type] / StockPerHp);
                if (damage <= 0)
                    continue;

                stock.Pending[type] -= damage * StockPerHp;
                _effects.DealDamage(uid, uid, damage, type, false);
            }

            if (_mobState.IsDead(uid))
                continue;

            var healing = (int) (stock.Healing / StockPerHp);
            if (healing <= 0)
                continue;

            stock.Healing -= healing * StockPerHp;
            _dying.RestoreHitPoints(uid, healing);
        }
    }
}
