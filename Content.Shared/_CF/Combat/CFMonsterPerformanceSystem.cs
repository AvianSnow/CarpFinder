using System.Linq;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Time;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFGoblinWarSongComponent : Component;

[RegisterComponent]
public sealed partial class CFWarSongImmunityComponent : Component
{
    public TimeSpan Until;
}

[RegisterComponent]
public sealed partial class CFInspiringDisplayComponent : Component;

[RegisterComponent]
public sealed partial class CFCavernMageComponent : Component
{
    public TimeSpan DisplayUntil;
}

public sealed partial class CFMonsterPerformanceSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFTemporaryHpSystem _hp = default!;

    private IEnumerable<EntityUid> Nearby(EntityUid user)
    {
        var here = _transform.GetMapCoordinates(user);
        return _lookup.GetEntitiesInRange<CFCombatantComponent>(here, 6.25f)
            .OrderBy(x => (_transform.GetWorldPosition(x) - here.Position).LengthSquared())
            .Select(x => x.Owner);
    }

    private bool CanHear(EntityUid action, EntityUid user, EntityUid target)
    {
        return user != target && HasComp<CFCombatantComponent>(target) && _effects.CanTarget(action, user, target)
            && !_conditions.Deafened(target)
            && !_conditions.IsImmuneToTraits(target, CompOrNull<CFTraitComponent>(action)?.Traits)
            && _interaction.InRangeUnobstructed(user, target, 6.25f);
    }

    public bool CanSingTo(EntityUid action, EntityUid user, EntityUid foe)
    {
        return !(CompOrNull<CFWarSongImmunityComponent>(foe)?.Until > _timing.CurTime)
            && CanHear(action, user, foe);
    }

    [SubscribeLocalEvent]
    private void OnSong(Entity<CFGoblinWarSongComponent> action, ref CFActivityTargetEvent args)
    {
        if (args.Handled || !_net.IsServer)
            return;

        var user = args.Performer;
        var target = args.Target;
        if (!CanSingTo(action, user, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-act-cannot-target"), user, user);
            return;
        }

        var listeners = new List<EntityUid> { target };
        foreach (var other in Nearby(user))
        {
            if (other == target || !CanSingTo(action, user, other))
                continue;
            listeners.Add(other);
            break;
        }

        var traits = CompOrNull<CFTraitComponent>(action)?.Traits;
        var results = _conditions.RollGroupCharisma(user, "Performance", listeners, 0,
            foe => 10 + _conditions.GazeDefenseModifier(foe, CFDefenseType.Will, traits));
        args.Handled = results.Count > 0;
        for (var i = 0; i < results.Count; i++)
        {
            var foe = listeners[i];
            if (results[i] == CFDegree.CriticalFailure)
            {
                var query = EntityQueryEnumerator<CFTimeComponent>();
                var duration = query.MoveNext(out var clock) && clock.TryGetRealSeconds(3600f, CFTimeScale.CarpFinder, out var seconds)
                    ? seconds : 900f;
                EnsureComp<CFWarSongImmunityComponent>(foe).Until = _timing.CurTime + TimeSpan.FromSeconds(duration);
            }
            else if (results[i].IsSuccess())
            {
                var duration = results[i] == CFDegree.CriticalSuccess ? 60f : 6f;
                _bonuses.AddBonus(foe, CFBonusStat.Will, CFBonusType.Status, -1, duration, source: "goblin-song", label: Loc.GetString("cf-factor-goblin-song"));
                _bonuses.AddBonus(foe, CFBonusStat.Perception, CFBonusType.Status, -1, duration, source: "goblin-song", label: Loc.GetString("cf-factor-goblin-song"));
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnSpend(Entity<CFCavernMageComponent> mage, ref CFActionsSpentEvent args)
    {
        if (args.Actions > 0)
            mage.Comp.DisplayUntil = TimeSpan.Zero;
    }

    // Pay for the cast first. Every later expenditure closes this window.
    [SubscribeLocalEvent(after: [typeof(CFActionPoolSystem)])]
    private void OnCast(Entity<CFSpellComponent> spell, ref ActionPerformedEvent args)
    {
        var user = args.Performer;
        if (!_net.IsServer || !TryComp(user, out CFCavernMageComponent? mage))
            return;

        mage.DisplayUntil = _timing.CurTime + TimeSpan.FromSeconds(6);
        if (HasComp<ActorComponent>(user))
            return;

        foreach (var action in _actions.GetActions(user))
        {
            if (!HasComp<CFInspiringDisplayComponent>(action))
                continue;
            foreach (var ally in Nearby(user))
            {
                if (!CanInspire(action, user, ally))
                    continue;

                _actions.PerformAction(user, action, new CFActivityTargetEvent { Target = ally }, predicted: false);
                return;
            }
        }
    }

    private bool CanInspire(EntityUid action, EntityUid user, EntityUid ally)
    {
        return CompOrNull<CFCavernMageComponent>(user)?.DisplayUntil > _timing.CurTime
            && CompOrNull<CFTraitComponent>(ally)?.HasTrait("Kobold") == true
            && CompOrNull<CFCombatantComponent>(ally)?.TemporaryHp < 4 && CanHear(action, user, ally);
    }

    [SubscribeLocalEvent]
    private void OnDisplay(Entity<CFInspiringDisplayComponent> action, ref CFActivityTargetEvent args)
    {
        if (args.Handled || !_net.IsServer)
            return;
        if (!CanInspire(action, args.Performer, args.Target))
        {
            _popup.PopupEntity(Loc.GetString("cf-display-unavailable"), args.Performer, args.Performer);
            return;
        }

        args.Handled = _hp.Grant(args.Target, 4, 6f, "inspiring-display");
    }
}
