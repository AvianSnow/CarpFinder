using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Robust.Shared.Network;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

/// <summary>Rules use the creature's size category, independent of cosmetic height and width.</summary>
public sealed partial class CFSizeSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public CFSize Size(EntityUid uid) => CompOrNull<CFCombatantComponent>(uid)?.Size ?? CFSize.Medium;

    private const float BodyRadius = 0.35f;
    private const float TouchAllowance = 0.125f;
    private const float TinyReach = BodyRadius * 1.5f + TouchAllowance;
    private const float DefaultSwing = 1.5f;

    public float SpaceRadius(EntityUid uid) => Size(uid) == CFSize.Tiny ? BodyRadius / 2 : BodyRadius + ExtraRadius(uid);

    /// <summary>What a body bigger than the usual one adds to any distance measured from its centre.</summary>
    public float ExtraRadius(EntityUid uid) => Size(uid) switch
    {
        CFSize.Large => BodyRadius,
        CFSize.Huge => 2 * BodyRadius,
        CFSize.Gargantuan => 3 * BodyRadius,
        _ => 0f,
    };

    private bool Enlarged(EntityUid user)
    {
        return CompOrNull<Content.Shared.CF.Spells.CFHumanoidFormComponent>(user)?.Enlarged == true;
    }

    private float GrowthRange(EntityUid user)
    {
        return Enlarged(user) ? CFFlanking.Ss14SwingRange(10) - CFFlanking.Ss14SwingRange(5) : 0f;
    }

    // A Tiny creature has to share its foe's space. Permit contact between two hard circles with
    // a little tolerance for movement. A weapon with explicit reach still grants its extra 5 feet.
    public float Reach(EntityUid user, int feet)
    {
        if (feet <= 0)
            return 0f;

        feet = Math.Max(feet, CompOrNull<CFCombatantComponent>(user)?.NaturalReachFeet ?? 5);
        var reach = CFFlanking.ReachInUnits(feet + (Enlarged(user) ? 5 : 0));
        return Size(user) switch
        {
            CFSize.Tiny => reach - CFMelee.MeleeRange + TinyReach,
            _ => reach + ExtraRadius(user),
        };
    }

    public float SensorRadius(EntityUid user, int feet)
    {
        if (feet <= 0)
            return 0f;

        // A sensor touches the far body's edge before its center.
        return Reach(user, feet) - (Size(user) == CFSize.Tiny ? BodyRadius : 0f);
    }

    /// <summary>For checks measured between centers. Stock interaction already measures from surface to surface.</summary>
    public float ReachTo(EntityUid user, EntityUid target, int feet = CFFlanking.DefaultReachFeet)
    {
        if (feet <= 0)
            return 0f;

        return Reach(user, feet) + ExtraRadius(target);
    }

    public bool InReach(EntityUid user, EntityUid target, int feet = CFFlanking.DefaultReachFeet)
    {
        if (feet <= 0)
            return false;

        var range = ReachTo(user, target, feet);
        var from = _transform.GetMapCoordinates(user);
        var to = _transform.GetMapCoordinates(target);
        return from.MapId == to.MapId && (to.Position - from.Position).LengthSquared() <= range * range;
    }

    // The usual swing checks 1.5 tiles between surfaces, and cannot be set to zero (unlimited).
    public float SwingRange(EntityUid user, float range)
    {
        var natural = CompOrNull<CFCombatantComponent>(user)?.NaturalReachFeet ?? 5;
        if (natural > 5)
            range = Math.Max(range, CFFlanking.Ss14SwingRange(natural));

        range += GrowthRange(user);
        return Size(user) == CFSize.Tiny ? TouchAllowance + Math.Max(0f, range - DefaultSwing) : range;
    }

    public float CenterRange(EntityUid user, EntityUid target, float ordinaryRange)
    {
        var natural = CompOrNull<CFCombatantComponent>(user)?.NaturalReachFeet ?? 5;
        if (natural > 5)
            ordinaryRange = Math.Max(ordinaryRange, CFFlanking.Ss14SwingRange(natural));

        ordinaryRange += GrowthRange(user);
        var reach = Size(user) switch
        {
            CFSize.Tiny => TinyReach + Math.Max(0f, ordinaryRange - DefaultSwing),
            _ => ordinaryRange + ExtraRadius(user),
        };
        return reach + ExtraRadius(target);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFCombatantComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsServer)
            ApplySpace(ent.Owner, ent.Comp);
    }

    /// <summary>Apply a late character build or a change to an already spawned body.</summary>
    public void SetSize(EntityUid uid, CFCombatantComponent combat, CFSize size, bool scaleSprite = false)
    {
        if (!_net.IsServer)
            return;

        if (combat.Size != size)
        {
            combat.Size = size;
            Dirty(uid, combat);
            EntityManager.System<CFFlankingSystem>().RefreshReach(uid);
        }

        ApplySpace(uid, combat);
        if (!scaleSprite)
            return;

        var body = EnsureComp<CFBodySizeComponent>(uid);
        body.Height = size == CFSize.Medium ? 1f : CFBodySize.For(size).Middle;
        body.Width = 1f;
        Dirty(uid, body);
    }

    // Only the stock body circle changes. Reach sensors, custom shapes and cosmetic sliders stay independent.
    private void ApplySpace(EntityUid uid, CFCombatantComponent combat)
    {
        var scale = combat.Size switch
        {
            CFSize.Tiny => 0.5f,
            CFSize.Large => 2f,
            CFSize.Huge => 3f,
            CFSize.Gargantuan => 4f,
            _ => 1f,
        };
        if (scale == 1f && combat.NormalRadius == null)
            return;

        if (_fixtures.GetFixtureOrNull(uid, "fix1") is not { Hard: true, Shape: PhysShapeCircle circle } fixture)
            return;

        combat.NormalRadius ??= circle.Radius;
        _physics.SetRadius(uid, "fix1", fixture, circle, combat.NormalRadius.Value * scale);
    }

    /// <summary>Aggressive Block and Brutish Shove have their own limit, separate from ordinary Athletics checks.</summary>
    public bool CanShoveOnStrike(EntityUid user, EntityUid target)
    {
        if (HasComp<CFFormationComponent>(target))
            return false;

        var extra = CompOrNull<CFCombatOptionsComponent>(user)?.PowerfulShove == true ? 2 : 0;
        return (int) Size(target) <= (int) Size(user) + extra;
    }

    public bool CanManeuver(EntityUid user, EntityUid target, bool disarm = false)
    {
        if (HasComp<CFFormationComponent>(target) || !TryComp(user, out CFCombatantComponent? combat))
            return false;

        var difference = (int) Size(target) - (int) combat.Size;
        if (difference <= 1 || disarm && difference == 2 && CompOrNull<CFActiveStanceComponent>(user)?.InDisarmingStance == true)
            return true;

        if (!TryComp(user, out CFCombatOptionsComponent? options))
            return false;

        if (options.LargerThanLife && _armor.TryGetWornArmor(user, out var armor)
            && armor.Comp.Category == CFArmorCategory.Heavy)
            difference--;

        if (difference <= 1)
            return true;

        return options.TitanWrestler && (difference <= 2
            || difference == 3 && CFDefense.SkillRank(_prototypes, combat, "Athletics") == CFProficiencyRank.Legendary);
    }
}
