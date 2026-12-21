using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Time;
using Content.Shared.CF.ZLevels.Flight;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFSkillActionSystem
{
    /// <summary>Each traveler has a personal allowance each round, in world seconds.</summary>
    public float HustleLeft(EntityUid user)
    {
        if (!TryComp(user, out CFAbilityScoreComponent? stats))
            return 0f;
        var blocks = Math.Max(1, stats.GetModifier(CFAbility.Constitution));
        var warmarch = CompOrNull<CFCombatOptionsComponent>(user)?.Warmarch == true;
        var spent = CompOrNull<CFSkillActionsComponent>(user)?.HustledSeconds ?? 0f;
        return Math.Max(0f, blocks * (warmarch ? 1200f : 600f) - spent);
    }

    private bool CanHustle(EntityUid user)
    {
        return CanStride(user) && !EntityManager.System<CFFightSystem>().IsFighting(user);
    }

    private bool CanStride(EntityUid user)
    {
        if (CompOrNull<CFSkillActionsComponent>(user) is { CoveringTracks: true } or { Wedged: true }
            || !HasComp<CFCombatantComponent>(user) || !_mobState.IsAlive(user)
            || _conditions.Incapacitated(user) || _conditions.IsProne(user)
            || _conditions.Has(user, CFConditionKind.Restrained)
            || CompOrNull<CFConditionComponent>(user) is { Grabbed: true } or { Immobilized: true }
            || CompOrNull<BuckleComponent>(user)?.Buckled == true
            || CompOrNull<CFTerrainWalkerComponent>(user)?.Water is CFWaterState.Swimming or CFWaterState.Submerged
            || HasComp<CFLeapingComponent>(user) || HasComp<CFGlidingComponent>(user)
            || EntityManager.System<CFCreatureFlightSystem>().CanFly(user)
            || EntityManager.System<CFSharedZFlightSystem>().IsInFlight(user))
            return false;

        var transform = Transform(user);
        return transform.GridUid is { } grid && transform.ParentUid == grid;
    }

    private void AddHustle(EntityUid user, GetVerbsEvent<InteractionVerb> args)
    {
        var active = CompOrNull<CFSkillActionsComponent>(user)?.Hustling == true;
        if (!active && !CanHustle(user))
            return;

        var minutes = (int) Math.Ceiling(HustleLeft(user) / 60f);
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(active ? "cf-skill-hustle-stop" : "cf-skill-hustle", ("minutes", minutes)),
            Act = () => SetHustle(user, !active),
        });
    }

    public bool SetHustle(EntityUid user, bool active)
    {
        if (!Exists(user) || !HasComp<CFAbilityScoreComponent>(user))
            return false;

        var skills = EnsureComp<CFSkillActionsComponent>(user);
        if (skills.Hustling == active)
            return false;
        if (!active)
        {
            StopHustle(user, skills);
            return true;
        }

        if (!CanHustle(user))
            return false;
        if (HustleLeft(user) <= 0f)
        {
            _popup.PopupEntity(Loc.GetString("cf-skill-hustle-spent"), user, user);
            return false;
        }

        skills.Hustling = true;
        Dirty(user, skills);
        _speed.RefreshMovementSpeedModifiers(user);
        _popup.PopupEntity(Loc.GetString("cf-skill-hustle-started"), user, user);
        return true;
    }

    private void UpdateHustle(EntityUid user, CFSkillActionsComponent skills, float frameTime)
    {
        var clocks = EntityQueryEnumerator<CFTimeComponent>();
        skills.HustledSeconds += clocks.MoveNext(out var clock) && clock.InGameSecondsPerRealSecond > 0f
            ? clock.ToCarpFinderSeconds(frameTime)
            : 4f * frameTime;

        if (HustleLeft(user) <= 0f || !CanHustle(user))
            StopHustle(user, skills);
    }

    [SubscribeLocalEvent]
    private void OnFightStopsHustle(Entity<CFSkillActionsComponent> ent, ref CFFightStartedEvent args)
    {
        if (ent.Comp.Hustling)
            StopHustle(ent, ent.Comp);
    }

    private void StopHustle(EntityUid user, CFSkillActionsComponent skills)
    {
        skills.Hustling = false;
        Dirty(user, skills);
        _speed.RefreshMovementSpeedModifiers(user);
        _popup.PopupEntity(Loc.GetString(HustleLeft(user) <= 0f ? "cf-skill-hustle-spent" : "cf-skill-hustle-stopped"),
            user, user);
    }
}
