using System.Numerics;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFSpriteSparkComponent : Component
{
    /// <summary>Null uses the original heritage attack. The upgrade grants exactly one alternate Strike.</summary>
    [DataField]
    public string? Element;
}

public sealed partial class CFSpriteSparkSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static (string Damage, string Name) Heritage(string? heritage) => heritage switch
    {
        "Draxie" => ("Mental", "cf-sprite-spark-draxie"),
        "Grig" => ("Sonic", "cf-sprite-spark-grig"),
        "Melixie" => ("Poison", "cf-sprite-spark-melixie"),
        "Nyktera" => ("Sonic", "cf-sprite-spark-nyktera"),
        "Pixie" => ("Mental", "cf-sprite-spark-pixie"),
        _ => ("Fire", "cf-sprite-spark-luminous"),
    };

    private string? HeritageOf(EntityUid user)
        => CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage?.Id;

    public CFStrikeWeaponStats? Stats(EntityUid user, CFSpriteSparkComponent spark)
    {
        if (!_features.HasFeat(user, "CFSpritesSpark"))
            return null;

        var upgraded = _features.HasFeat(user, "CFElementalSpark");
        if (spark.Element is { } element && (!upgraded ||
            _features.Pick(user, "CFElementalSpark") != CFOptionChoices.NamedPrefix + element))
            return null;

        var damage = spark.Element switch
        {
            null => Heritage(HeritageOf(user)).Damage,
            "Water" => "Bludgeoning",
            "Wood" => "Vitality",
            "Fire" => "Fire",
            "Earth" => "Piercing",
            "Metal" => "Slashing",
            _ => null,
        };
        if (damage == null)
            return null;

        return new CFStrikeWeaponStats(1, 4, damage, CFMelee.UnarmedProficiency,
            new CFWeaponTraits { Unarmed = true }, Ranged: true, RangeIncrementFeet: upgraded ? 30 : 20)
        {
            UnarmedGroup = CFWeaponGroup.Sling,
        };
    }

    [SubscribeLocalEvent]
    private void OnSpark(Entity<CFSpriteSparkComponent> action, ref CFActivityTargetEvent args)
    {
        if (args.Handled || !_net.IsServer)
            return;

        var user = args.Performer;
        var target = args.Target;
        if (Stats(user, action.Comp) is not { } shot || user == target || !_mobs.IsAlive(user)
            || _conditions.Incapacitated(user) || _conditions.CannotActHostile(user)
            || _conditions.IsCharmedAgainst(user, target) || !_effects.CanTarget(action, user, target)
            || shot.DamageType == "Vitality" && !CFVitalEnergies.Harms(EntityManager, target, CFVitalEnergy.Vitality))
        {
            _popup.PopupEntity(Loc.GetString("cf-act-cannot-target"), user, user);
            return;
        }

        // This is a hard maximum. Ordinary ranged weapons allow further increments at a penalty.
        var here = _transform.GetMapCoordinates(user);
        var there = _transform.GetMapCoordinates(target);
        var range = shot.RangeIncrementFeet / CFMelee.FeetPerTile;
        if (here.MapId != there.MapId || Vector2.DistanceSquared(here.Position, there.Position) > range * range
            || !_effects.CanReachCreature(user, here, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-sprite-spark-range", ("feet", shot.RangeIncrementFeet)), user, user);
            return;
        }

        args.Handled = true;
        if (action.Comp.Element == null)
            _popup.PopupEntity(Loc.GetString(Heritage(HeritageOf(user)).Name), user);
        _strikes.PerformStrike(user, target, shot, action.Owner, melee: false);
        _strikes.ReactiveStrike(user);
    }
}
