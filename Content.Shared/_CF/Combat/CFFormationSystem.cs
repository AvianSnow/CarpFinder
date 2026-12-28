using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>A swarm occupies one ten-foot square. Troops start with four contiguous ten-foot segments.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFFormationComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Segments;

    [DataField]
    public int Threshold;

    [DataField]
    public int AreaWeakness;

    [AutoNetworkedField]
    public bool Column;

    public bool SingleAction;
    public TimeSpan NextAttack;
    public Vector2 FormedAt;
    public readonly HashSet<EntityUid> Hampered = new();

    public bool Troop => Segments > 0;

    public Vector2 Center(int index)
    {
        if (!Troop)
            return Vector2.Zero;
        if (Column)
            return new Vector2(0, 2 * index - Segments + 1);
        return new Vector2(index % 2 == 0 ? -1 : 1, Segments == 2 ? 0 : index < 2 ? -1 : 1);
    }

    public bool Contains(Vector2 relative, float extra = 0f)
    {
        for (var i = 0; i < Math.Max(1, Segments); i++)
        {
            var diff = Vector2.Abs(relative - Center(i));
            if (Math.Max(diff.X, diff.Y) <= 1f + extra)
                return true;
        }

        return false;
    }
}

public sealed partial class CFFormationSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    private TimeSpan _nextCheck;

    // A single attack may cross one threshold, but must stop above the next one.
    public static int LimitDamage(CFFormationComponent formation, CFCombatantComponent hp, int damage, bool area = false)
    {
        if (area || formation.Segments < 3)
            return damage;

        var floor = (formation.Segments - 3) * formation.Threshold + 1;
        return Math.Min(damage, Math.Max(0, hp.CurrentHp - floor));
    }

    [SubscribeLocalEvent]
    private void OnDamage(Entity<CFFormationComponent> ent, ref CFDamagedEvent args)
    {
        if (ent.Comp.Segments <= 2 || !TryComp(ent, out CFCombatantComponent? hp))
            return;

        while (ent.Comp.Segments > 2 && hp.CurrentHp <= (ent.Comp.Segments - 2) * ent.Comp.Threshold)
        {
            ent.Comp.Segments--;
            hp.MaxHp = (ent.Comp.Segments - 1) * ent.Comp.Threshold;
            Dirty(ent.Owner, hp);
            Dirty(ent);
        }
    }

    public bool CanReach(Entity<CFFormationComponent> ent, EntityUid target)
    {
        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.GetMapCoordinates(target);
        return here.MapId == there.MapId && ent.Comp.Contains(there.Position - here.Position, ent.Comp.Troop ? 1f : 0f)
            && _effects.CanReachCreature(ent, here, target);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFFormationComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Disarm || args.Target == null && args.Weapon == null)
            return;
        if (ent.Comp.NextAttack > _timing.CurTime || args.Target is { } target && !CanReach(ent, target))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFFormationComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer(ent.Comp.Troop ? "CFActMonsterOnslaught" : "CFActMonsterSwarmBites"));
        if (!ent.Comp.Troop)
            return;

        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterOneAction"));
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterFormUp"));
    }

    [SubscribeLocalEvent]
    private void OnButtonState(Entity<CFFormationComponent> ent, ref CFMonsterButtonStateEvent args)
    {
        switch (args.Button)
        {
            case CFMonsterButton.FormationAttack:
                args.Enabled = ent.Comp.NextAttack <= _timing.CurTime;
                break;
            case CFMonsterButton.FormationOneAction:
                args.Toggled = ent.Comp.SingleAction;
                break;
            case CFMonsterButton.FormUp:
                args.Toggled = ent.Comp.Column;
                break;
        }
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFFormationComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        switch (args.Button)
        {
            case CFMonsterButton.FormationAttack:
                args.Done = Attack(ent, paid: false);
                break;
            case CFMonsterButton.FormationOneAction:
                ent.Comp.SingleAction = !ent.Comp.SingleAction;
                args.Done = true;
                break;
            case CFMonsterButton.FormUp:
                args.Done = FormUp(ent);
                break;
        }
    }

    public bool FormUp(Entity<CFFormationComponent> ent)
    {
        if (!ent.Comp.Troop || !_mobs.IsAlive(ent) || _conditions.Incapacitated(ent)
            || _conditions.Has(ent, CFConditionKind.Immobilized))
            return false;

        var here = _transform.GetMapCoordinates(ent);
        for (var i = 0; i < ent.Comp.Segments; i++)
        {
            var offset = ent.Comp.Column
                ? new Vector2(i % 2 == 0 ? -1 : 1, ent.Comp.Segments == 2 ? 0 : i < 2 ? -1 : 1)
                : new Vector2(0, 2 * i - ent.Comp.Segments + 1);
            if (!_effects.CanReachPoint(ent, here.Offset(offset)))
                return false;
        }

        if (!_pool.TrySpendActions(ent, 1))
            return false;

        ent.Comp.Column = !ent.Comp.Column;
        ent.Comp.FormedAt = here.Position;
        Dirty(ent);
        return true;
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer || _timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(0.1);
        var query = EntityQueryEnumerator<CFFormationComponent>();
        while (query.MoveNext(out var uid, out var formation))
        {
            if (!formation.Troop)
                continue;

            var here = _transform.GetMapCoordinates(uid);
            if (formation.Column && Vector2.DistanceSquared(formation.FormedAt, here.Position) >= 0.01f)
            {
                formation.Column = false;
                Dirty(uid, formation);
            }

            var alive = _mobs.IsAlive(uid);
            foreach (var other in formation.Hampered)
            {
                if (!TerminatingOrDeleted(other))
                {
                    var there = _transform.GetMapCoordinates(other);
                    if (alive && here.MapId == there.MapId && formation.Contains(there.Position - here.Position))
                        continue;
                    _terrain.SetHampered(other, uid, false);
                }
                formation.Hampered.Remove(other);
            }

            if (!alive)
                continue;
            foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(here, 5f))
            {
                if (other != uid && formation.Contains(_transform.GetWorldPosition(other) - here.Position)
                    && formation.Hampered.Add(other))
                    _terrain.SetHampered(other, uid, true);
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFFormationComponent> ent, ref ComponentShutdown args)
    {
        foreach (var other in ent.Comp.Hampered)
        {
            if (!TerminatingOrDeleted(other))
                _terrain.SetHampered(other, ent.Owner, false);
        }
    }

    // GOAP and ordinary player swings have already paid for the first action.
    public bool Attack(Entity<CFFormationComponent> ent, bool paid)
    {
        if (!_net.IsServer || ent.Comp.NextAttack > _timing.CurTime || !_mobs.IsAlive(ent)
            || _conditions.Incapacitated(ent) || _conditions.CannotActHostile(ent)
            || _conditions.Has(ent, CFConditionKind.Asleep) || _conditions.Has(ent, CFConditionKind.Paralyzed))
            return false;

        var victims = new List<EntityUid>();
        foreach (var (uid, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(Transform(ent).Coordinates, 6f))
        {
            if (uid != ent.Owner && _mobs.IsAlive(uid) && _effects.CanTarget(ent, ent, uid) && CanReach(ent, uid))
                victims.Add(uid);
        }

        if (victims.Count == 0 || !paid && !_pool.TrySpendActions(ent, 1))
            return false;

        var troop = ent.Comp.Troop;
        var extra = troop && (!ent.Comp.SingleAction || !HasComp<ActorComponent>(ent))
            && _pool.CanAffordActions(ent, 1) && _pool.TrySpendActions(ent, 1);
        var rolled = troop ? _effects.Roll(2, 6, extra ? 9 : 5) : _effects.Roll(1, 6, 0);
        if (troop)
            ent.Comp.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(6);

        _popup.PopupEntity(Loc.GetString(troop ? "cf-troop-onslaught" : "cf-swarm-bites"), ent);
        foreach (var target in victims)
        {
            var degree = _conditions.RollDefense(target, CFDefenseType.Reflex, troop ? 18 : 17, out _, source: ent.Owner);
            var damage = degree switch
            {
                CFDegree.CriticalSuccess => 0,
                CFDegree.Success => rolled / 2,
                CFDegree.CriticalFailure => rolled * 2,
                _ => rolled,
            };
            if (damage > 0)
                _effects.DealDamage(ent, target, damage, troop ? "Bludgeoning" : "Piercing",
                    critical: degree == CFDegree.CriticalFailure, area: true);
            if (!troop && !degree.IsSuccess() && _mobs.IsAlive(target))
                EntityManager.System<CFAfflictionSystem>().Expose(target, "PutridPlague");
        }
        return true;
    }
}
