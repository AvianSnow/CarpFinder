using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Surfaces;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// Breaks a <see cref="CFBombComponent"/> on its thrown Strike, or where it lands, and splashes the creatures round it.
/// The Strike itself is <c>CFStrikeSystem</c>'s: the attack roll, the multiple attack penalty and the hit's damage.
/// </summary>
public sealed partial class CFBombSystem : EntitySystem
{
    /// <summary>Splash reaches 5 feet: the next tile over, with a little slack for a body on its edge.</summary>
    private const float SplashRange = 1.2f;

    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private Content.Shared.CF.Factions.CFFactionSystem _factions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CFShatterSystem _shatter = default!;
    [Dependency] private CFSurfaceReactionSystem _surfaces = default!;

    [SubscribeLocalEvent]
    private void OnResolved(Entity<CFBombComponent> bomb, ref CFStrikeResolvedEvent args)
    {
        if (!_net.IsServer || args.Melee || !TryComp(bomb, out CFWeaponComponent? weapon))
            return;

        // An object can be gone by now, broken by the hit.
        var at = Transform(TerminatingOrDeleted(args.Target) ? bomb.Owner : args.Target).Coordinates;
        if (!_shatter.TryBreak((bomb, EnsureComp<CFShatterComponent>(bomb)), at, out _))
            return;

        var type = weapon.DamageType;
        if (args.Degree.IsSuccess())
        {
            var critical = args.Degree == CFDegree.CriticalSuccess;
            var times = critical ? 2 : 1;
            _bonuses.AddPersistent(args.Target, bomb.Comp.PersistentType ?? type,
                bomb.Comp.PersistentDice * times, bomb.Comp.PersistentDie, bomb.Comp.Persistent * times, args.User);

            var effects = critical && bomb.Comp.OnCritical.Count > 0 ? bomb.Comp.OnCritical : bomb.Comp.OnHit;
            if (effects.Count > 0 && HasComp<MobStateComponent>(args.Target))
                _effects.Run(effects, _effects.BuildArgs(bomb, args.User, args.Target, null, null, out _));

            if (bomb.Comp.OffGuardSeconds > 0f)
                _conditions.SetOffGuardAll(args.Target, bomb.Comp.OffGuardSeconds);
        }

        _surfaces.TouchAround(at, type.Id, args.User);
        if (args.Degree != CFDegree.CriticalFailure && bomb.Comp.Splash > 0)
            Splash(bomb, args.User, args.Target, at, type.Id);
    }

    /// <summary>A throw that reached nobody. It still splashes whoever stands where it broke.</summary>
    [SubscribeLocalEvent]
    private void OnShattered(Entity<CFBombComponent> bomb, ref CFShatteredEvent args)
    {
        if (!TryComp(bomb, out CFWeaponComponent? weapon))
            return;

        _surfaces.TouchAround(args.Coordinates, weapon.DamageType.Id, args.User);
        if (bomb.Comp.Splash > 0)
            Splash(bomb, args.User, null, args.Coordinates, weapon.DamageType.Id);
    }

    private void Splash(Entity<CFBombComponent> bomb, EntityUid? user, EntityUid? target, EntityCoordinates at, string damageType)
    {
        var splashed = new HashSet<Entity<MobStateComponent>>();
        _lookup.GetEntitiesInRange(at, SplashRange, splashed);

        // A Bomber keeps the splash off its allies, and from level 5 makes it at least its Intelligence modifier.
        var bomber = CompOrNull<CFCombatOptionsComponent>(user)?.BomberField == true;
        var amount = bomb.Comp.Splash;
        if (bomber && (CompOrNull<CFCombatantComponent>(user)?.Level ?? 1) >= 5)
            amount = Math.Max(amount, CompOrNull<Content.Shared.CF.Character.CFAbilityScoreComponent>(user)?.GetModifier(Content.Shared.CF.Character.CFAbility.Intelligence) ?? 0);

        var hurt = new HashSet<EntityUid>();
        var mirrors = EntityManager.System<Content.Shared.CF.Classes.CFMirrorSystem>();
        foreach (var creature in splashed)
        {
            if (_mobState.IsDead(creature, creature.Comp))
                continue;

            if (bomber && user is { } alchemist && creature.Owner != target
                && (creature.Owner == alchemist || !_factions.CanHarm(alchemist, creature)))
            {
                continue;
            }

            // One splash over a creature and its mirror image hurts it once.
            if (hurt.Add(mirrors.Real(creature)))
            {
                var backfire = user is { } thrower ? EntityManager.System<Content.Shared.CF.Items.CFBackfireSystem>().SplashResistance(creature, thrower) : 0;
                _effects.DealDamage(user ?? creature.Owner, creature, Math.Max(0, amount - backfire), damageType, critical: false, area: true);
            }
        }
    }
}
