using Content.Shared.Buckle.Components;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.ZLevels;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CF.Actions;

/// <summary>Trained Acrobatics through an optional gap. Ordinary narrow passages stay difficult terrain.</summary>
public sealed partial class CFSkillActionSystem
{
    private const float SqueezeSeconds = 15f;

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [SubscribeLocalEvent]
    private void OnCreviceVerbs(Entity<CFSqueezePassageComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanSqueeze(user, ent, out _))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-squeeze-verb"),
            Act = () => StartSqueeze(user, ent),
        });
    }

    private bool BesideCrevice(EntityUid user, EntityUid gap, out EntityCoordinates exit)
    {
        exit = default;
        if (!HasComp<CFSqueezePassageComponent>(gap) || Transform(gap) is not { Anchored: true, GridUid: { } grid }
            || Transform(user).ParentUid != grid || !TryComp(grid, out MapGridComponent? map))
            return false;

        var here = _maps.TileIndicesFor(grid, map, Transform(user).Coordinates);
        var wall = _maps.TileIndicesFor(grid, map, Transform(gap).Coordinates);
        var direction = wall - here;
        if (Math.Abs(direction.X) + Math.Abs(direction.Y) != 1)
            return false;

        exit = _maps.GridTileToLocal(grid, map, wall + direction);
        return true;
    }

    private bool CanSqueeze(EntityUid user, EntityUid gap, out EntityCoordinates exit)
    {
        if (!BesideCrevice(user, gap, out exit)
            || !_mobState.IsAlive(user) || _conditions.Incapacitated(user)
            || !HasComp<CFCombatantComponent>(user) || !HasComp<CFAbilityScoreComponent>(user)
            || Rank(user, "Acrobatics") < CFProficiencyRank.Trained
            || CompOrNull<CFSkillActionsComponent>(user)?.Wedged == true
            || CompOrNull<CFConditionComponent>(user) is { Grabbed: true } or { Immobilized: true }
            || _conditions.Has(user, CFConditionKind.Restrained)
            || CompOrNull<BuckleComponent>(user)?.Buckled == true
            || CompOrNull<PullableComponent>(user)?.BeingPulled == true || CompOrNull<PullerComponent>(user)?.Pulling != null
            || EntityManager.System<CFFightSystem>().IsFighting(user)
            || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(user, gap))
            return false;

        var grid = exit.EntityId;
        var map = Comp<MapGridComponent>(grid);
        var here = _maps.TileIndicesFor(grid, map, Transform(user).Coordinates);
        var there = _maps.TileIndicesFor(grid, map, exit);
        var edge = EntityManager.System<CFChasmEdgeSystem>();
        return !_maps.GetTileRef(grid, map, here).Tile.IsEmpty && edge.Solid(grid, map, here)
            && !_maps.GetTileRef(grid, map, there).Tile.IsEmpty && edge.Solid(grid, map, there)
            && !_turf.IsTileBlocked(grid, there, CollisionGroup.MobMask, map);
    }

    public bool StartSqueeze(EntityUid user, EntityUid gap)
    {
        if (!CanSqueeze(user, gap, out _))
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        var seconds = SqueezeSeconds;
        if (CompOrNull<CFCombatOptionsComponent>(user)?.QuickSqueeze == true)
        {
            // One five-foot tile at half Speed. A Stride takes one of the round's three actions.
            var speed = Math.Max(5, Comp<CFCombatantComponent>(user).SpeedFeet);
            seconds = 2f * CFMelee.FeetPerTile / (speed * 0.5f);
        }

        // Check at the halfway point. Only a critical success crosses in that time.
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, seconds / 2f,
            new CFSqueezeDoAfterEvent(), user, gap)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnSqueeze(Entity<CFSkillActionsComponent> ent, ref CFSqueezeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } gap || !CanSqueeze(ent, gap, out var exit))
            return;

        args.Handled = true;
        if (!args.SecondHalf)
        {
            var dc = Comp<CFSqueezePassageComponent>(gap).Dc;
            var result = _conditions.RollSkillAgainst(ent, "Acrobatics", CFAbility.Dexterity, dc, out _, also: CFBonusStat.Escape);
            switch (result)
            {
                case CFDegree.CriticalFailure:
                    ent.Comp.Crevice = gap;
                    ent.Comp.Wedged = true;
                    ent.Comp.NextWriggle = _timing.CurTime + TimeSpan.FromSeconds(SqueezeSeconds);
                    Dirty(ent);
                    _speed.RefreshMovementSpeedModifiers(ent.Owner);
                    _popup.PopupEntity(Loc.GetString("cf-squeeze-wedged"), ent, ent);
                    return;
                case CFDegree.Failure:
                    _popup.PopupEntity(Loc.GetString("cf-squeeze-failed"), ent, ent);
                    return;
                case CFDegree.Success:
                    args.SecondHalf = true;
                    args.Repeat = true;
                    return;
            }
        }

        _transform.SetCoordinates(ent, exit);
        _popup.PopupEntity(Loc.GetString("cf-squeeze-slipped"), ent, ent);
    }

    private void UpdateWedge(EntityUid user, CFSkillActionsComponent skills, TimeSpan now)
    {
        // Removing the rock or pulling the adventurer away also frees them. No other immobilization is cleared.
        if (BesideCrevice(user, skills.Crevice, out _) && _mobState.IsAlive(user))
        {
            if (now < skills.NextWriggle)
                return;

            skills.NextWriggle = now + TimeSpan.FromSeconds(SqueezeSeconds);
            var dc = Comp<CFSqueezePassageComponent>(skills.Crevice).Dc;
            if (_conditions.RollSkillAgainst(user, "Acrobatics", CFAbility.Dexterity, dc, out _, also: CFBonusStat.Escape) == CFDegree.CriticalFailure)
                return;
        }

        skills.Wedged = false;
        Dirty(user, skills);
        _speed.RefreshMovementSpeedModifiers(user);
        _popup.PopupEntity(Loc.GetString("cf-squeeze-free"), user, user);
    }
}
