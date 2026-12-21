using System.Linq;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Lighting;
using Content.Shared.CF.Time;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Actions;

/// <summary>Fascinating Performance and Focused Fascination, Player Core and Player Core 2.</summary>
public sealed partial class CFFascinatingPerformanceSystem : EntitySystem
{
    private static readonly ProtoId<CFFeatPrototype> Performance = "CFFascinatingPerformance";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFightSystem _fight = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFLightSystem _light = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public int AudienceLimit(EntityUid user)
    {
        if (!TryComp(user, out CFCombatantComponent? combat) || !_features.HasFeat(user, Performance))
            return 0;

        return CFDefense.SkillRank(_prototypes, combat, "Performance") switch
        {
            CFProficiencyRank.Legendary => int.MaxValue,
            CFProficiencyRank.Master => 10,
            CFProficiencyRank.Expert => 4,
            _ => 1,
        };
    }

    public bool Group(EntityUid user) => CompOrNull<CFPerformanceAudienceComponent>(user)?.Group == true;

    public void ToggleGroup(EntityUid user)
    {
        if (_net.IsServer && AudienceLimit(user) > 1)
            EnsureComp<CFPerformanceAudienceComponent>(user).Group = !Group(user);
    }

    public bool Immune(EntityUid user, EntityUid target)
    {
        return TryComp(user, out CFPerformanceAudienceComponent? audience)
            && audience.ImmuneUntil.GetValueOrDefault(target) > _timing.CurTime;
    }

    private bool CanWatch(EntityUid action, EntityUid user, EntityUid observer)
    {
        return observer != user && !Immune(user, observer)
            && _effects.CanTarget(action, user, observer)
            && !_conditions.Has(observer, CFConditionKind.Blinded)
            && !_conditions.IsImmuneToTraits(observer, CompOrNull<CFTraitComponent>(action)?.Traits)
            && _interaction.InRangeUnobstructed(user, observer, 6.25f)
            && !_stealth.IsUnseenBy(user, observer) && _light.Obscured(user, observer) != CFObscured.Hidden;
    }

    public static bool Fascinates(CFDegree degree, bool combat, bool higherLevel, bool focus)
    {
        if (!combat)
            return degree.IsSuccess();
        if (higherLevel)
            degree = degree switch
            {
                CFDegree.CriticalSuccess => CFDegree.Success,
                _ => CFDegree.Failure,
            };
        return focus ? degree.IsSuccess() : degree == CFDegree.CriticalSuccess;
    }

    private TimeSpan ImmunityTime()
    {
        var query = EntityQueryEnumerator<CFTimeComponent>();
        if (query.MoveNext(out var clock) && clock.TryGetRealSeconds(3600f, CFTimeScale.CarpFinder, out var seconds))
            return TimeSpan.FromSeconds(seconds);
        return TimeSpan.FromMinutes(15);
    }

    [SubscribeLocalEvent]
    private void OnPerform(Entity<CFFascinatingPerformanceComponent> action, ref CFActivityTargetEvent args)
    {
        if (args.Handled)
            return;
        if (_net.IsClient)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        var target = args.Target;
        if (!CanWatch(action, user, target))
        {
            _popup.PopupEntity(Loc.GetString(Immune(user, target) ? "cf-dance-immune" : "cf-act-cannot-target"), user, user);
            return;
        }

        var crowd = EnsureComp<CFPerformanceAudienceComponent>(user);
        var observers = new List<EntityUid> { target };
        var limit = crowd.Group ? AudienceLimit(user) : 1;
        if (limit > 1)
        {
            var here = _transform.GetMapCoordinates(user);
            var nearby = _lookup.GetEntitiesInRange<MobStateComponent>(here, 6.25f)
                .OrderBy(mob => (_transform.GetWorldPosition(mob) - here.Position).LengthSquared());
            foreach (var other in nearby)
            {
                if (other.Owner == target || !CanWatch(action, user, other))
                    continue;
                observers.Add(other.Owner);
                if (observers.Count == limit)
                    break;
            }
        }

        var traits = CompOrNull<CFTraitComponent>(action)?.Traits;
        var results = _conditions.RollGroupCharisma(user, "Performance", observers, 0,
            observer => 10 + _conditions.GazeDefenseModifier(observer, CFDefenseType.Will, traits));
        if (results.Count == 0)
            return;
        args.Handled = true;

        var now = _timing.CurTime;
        foreach (var (observer, end) in crowd.ImmuneUntil)
        {
            if (end <= now || !Exists(observer))
                crowd.ImmuneUntil.Remove(observer);
        }

        var options = CompOrNull<CFCombatOptionsComponent>(user);
        var focused = observers.Count == 1 && options?.FocusedFascination == true;
        var level = Comp<CFCombatantComponent>(user).Level;
        var expiry = now + ImmunityTime();
        for (var i = 0; i < results.Count; i++)
        {
            var observer = observers[i];
            crowd.ImmuneUntil[observer] = expiry;
            var higher = CompOrNull<CFCombatantComponent>(observer)?.Level > level;
            if (Fascinates(results[i], _fight.IsFighting(observer), higher, focused))
                _conditions.ApplyCondition(observer, CFConditionKind.Fascinated, 1, 6f, user, 0);
        }

        if (options?.Battledancer == true && results.Any(result => result.IsSuccess()))
            _conditions.GainPanache(user);
    }
}
