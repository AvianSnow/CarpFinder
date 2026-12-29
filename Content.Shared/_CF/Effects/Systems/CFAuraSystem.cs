using Content.Shared.CF.Algorithms;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Items;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>
/// Runs auras. It visits only creatures that have one, a few times a second, and asks the area lookup who stands in the
/// emanation, so the cost follows the number of auras and the creatures near them. A bonus goes on when a creature enters
/// and comes off when it leaves. Real time has no turns, so "at the end of your turn" is every 6 seconds.
/// </summary>
public sealed partial class CFAuraSystem : EntitySystem
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan EaseEvery = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan SpiritShieldsLast = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan FloorLasts = TimeSpan.FromSeconds(1);

    /// <summary>Courageous Anthem is a 60-foot emanation.</summary>
    public const int AnthemFeet = 60;

    private static readonly ProtoId<CFTraitPrototype> Fear = "Fear";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private CFTacticSystem _tactics = default!;
    [Dependency] private CFIkonSystem _ikons = default!;
    [Dependency] private CFStanceSystem _stances = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    private readonly CFBufferPool<Entity<MobStateComponent>> _nearby = new();
    private readonly CFBufferPool<EntityUid> _uids = new();
    private readonly List<int> _sizes = new();

    /// <param name="sizeFeet">A larger emanation than the aura has. 0 leaves it alone.</param>
    public void Add(EntityUid uid, IEnumerable<CFAuraEffect> effects, int sizeFeet = 0)
    {
        var aura = EnsureComp<CFAuraComponent>(uid);
        aura.Effects.AddRange(effects);
        aura.SizeFeet = Math.Max(aura.SizeFeet, sizeFeet);
        Dirty(uid, aura);
    }

    /// <summary>True if a living creature is inside this creature's aura right now.</summary>
    public bool Contains(EntityUid owner, EntityUid other)
    {
        return TryComp(owner, out CFAuraComponent? aura)
               && !_mobState.IsDead(other)
               && other != owner
               && Inside(_transform.GetMapCoordinates(owner), other, Radius(aura.SizeFeet));
    }

    /// <summary>Raises a held shield and starts Shields of the Spirit. False if there is no shield to raise.</summary>
    public bool RaiseSpiritShields(EntityUid uid)
    {
        if (!TryComp(uid, out CFAuraComponent? aura) || !_shields.TryGetUsableShield(uid, out var shield))
            return false;

        _shields.SetRaised(shield, true);
        aura.SpiritShieldsUntil = _timing.CurTime + SpiritShieldsLast;
        Refresh(uid, aura);
        return true;
    }

    /// <summary>The composition Courageous Anthem is.</summary>
    public const string AnthemId = "Anthem";

    /// <summary>Starts Courageous Anthem, or keeps it going, for <paramref name="lasts"/> from now.</summary>
    public void Anthem(EntityUid uid, TimeSpan lasts)
    {
        Compose(uid, AnthemId, AnthemEffects(), lasts);
    }

    /// <summary>True while Courageous Anthem is running on this creature.</summary>
    public bool AnthemActive(EntityUid uid)
    {
        return CompositionActive(uid, AnthemId);
    }

    /// <summary>
    /// Starts a composition, or keeps it going, for <paramref name="lasts"/> from now. It never shortens what is left of
    /// the same one. Another composition the creature was performing ends, as only one runs at a time. The composition's
    /// effects are added to the aura the first time, and only work while it runs.
    /// </summary>
    public void Compose(EntityUid uid, string id, IEnumerable<CFAuraEffect> effects, TimeSpan lasts)
    {
        var aura = EnsureComp<CFAuraComponent>(uid);
        if (!HasComposition(aura, id))
        {
            foreach (var effect in effects)
            {
                effect.Needs = CFAuraNeeds.Composition;
                effect.Composition = id;
                aura.Effects.Add(effect);
            }
        }

        var now = _timing.CurTime;
        var running = aura.Composition == id && now < aura.CompositionUntil;
        if (!running)
        {
            aura.Composition = id;
            aura.CompositionUntil = now + lasts;
        }
        else if (now + lasts > aura.CompositionUntil)
        {
            aura.CompositionUntil = now + lasts;
        }

        Dirty(uid, aura);

        // A running composition only needs its end pushed on: the usual checks keep who is inside up to date.
        if (!running)
            Refresh(uid, aura);
    }

    /// <summary>True while this composition, or with no id any composition, is running on the creature.</summary>
    public bool CompositionActive(EntityUid uid, string? id = null)
    {
        return TryComp(uid, out CFAuraComponent? aura)
               && _timing.CurTime < aura.CompositionUntil
               && (id == null || aura.Composition == id);
    }

    /// <summary>The composition the creature last performed, which an instrument keeps going. Anthem if it has none.</summary>
    public string LastComposition(EntityUid uid)
    {
        return TryComp(uid, out CFAuraComponent? aura) && !string.IsNullOrEmpty(aura.Composition) ? aura.Composition : AnthemId;
    }

    private static bool HasComposition(CFAuraComponent aura, string id)
    {
        foreach (var effect in aura.Effects)
        {
            if (effect.Needs == CFAuraNeeds.Composition && effect.Composition == id)
                return true;
        }

        return false;
    }

    private static CFAuraEffect[] AnthemEffects()
    {
        return new[]
        {
            AnthemEffect(CFBonusStat.AttackRoll, null),
            AnthemEffect(CFBonusStat.Damage, null),
            AnthemEffect(CFBonusStat.Saves, Fear),
        };
    }

    private static CFAuraEffect AnthemEffect(CFBonusStat stat, ProtoId<CFTraitPrototype>? trait)
    {
        return new CFAuraEffect
        {
            Affects = CFAuraAffects.Allies,
            SizeFeet = AnthemFeet,
            IncludeSelf = true,
            Stat = stat,
            Type = CFBonusType.Status,
            Value = 1,
            Trait = trait,
        };
    }

    /// <summary>Call when <paramref name="attacker"/> makes an attack against <paramref name="target"/>, hit or miss.</summary>
    public void NoteAttacked(EntityUid target, EntityUid attacker)
    {
        if (!_net.IsServer || !TryComp(target, out CFAuraRetaliationComponent? retaliation) || !_mobState.IsAlive(attacker))
            return;

        // One extra die for every 2 ranks above the first, by the owner's focus spell rank.
        var level = CompOrNull<CFCombatantComponent>(retaliation.AuraOwner)?.Level ?? 1;
        var dice = 1 + (CFCasting.CantripRank(level) - 1) / 2;
        var damage = 0;
        for (var i = 0; i < dice; i++)
        {
            damage += _random.Next(1, retaliation.Die + 1);
        }

        _effects.DealDamage(retaliation.AuraOwner, attacker, damage, retaliation.DamageType, critical: false);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<CFNeedsShieldComponent> ent, ref ActionAttemptEvent args)
    {
        if (_shields.TryGetUsableShield(args.User, out _))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("cf-spell-needs-shield");
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFAuraComponent> ent, ref ComponentShutdown args)
    {
        foreach (var (index, inside) in ent.Comp.Inside)
        {
            foreach (var target in inside)
            {
                Leave(ent, ent.Comp.Effects[index], index, target);
            }
        }

        ent.Comp.Inside.Clear();
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFAuraComponent>();
        while (query.MoveNext(out var uid, out var aura))
        {
            if (now < aura.NextCheck)
                continue;

            aura.NextCheck = now + CheckEvery;
            Refresh(uid, aura);
        }
    }

    private void Refresh(EntityUid uid, CFAuraComponent aura)
    {
        var now = _timing.CurTime;
        var alive = _mobState.IsAlive(uid);
        var origin = _transform.GetMapCoordinates(uid);
        var ease = now >= aura.NextEase;

        // Effects of one size on one side usually follow each other, and then share a lookup.
        using var list = _uids.Rent();
        (int Size, CFAuraAffects Affects, EntityUid Center)? held = null;
        var bannerFeet = 0;
        _sizes.Clear();
        var sizes = _sizes;

        for (var index = 0; index < aura.Effects.Count; index++)
        {
            var effect = aura.Effects[index];
            if (!aura.Inside.TryGetValue(index, out var inside))
                aura.Inside[index] = inside = new HashSet<EntityUid>();

            // Swapped with the old set at the end, so a quiet aura makes no garbage.
            var current = aura.Spare;
            current.Clear();
            if (alive && NeedsMet(uid, aura, effect))
            {
                var size = effect.SizeFeet > 0 ? effect.SizeFeet : aura.SizeFeet;
                if (effect.Needs == CFAuraNeeds.HoldingLantern && HasComp<CFLanternAdeptComponent>(uid))
                    size = CFLanternSystem.AdeptFeet;
                var center = uid;
                var point = origin;
                if (effect.Needs == CFAuraNeeds.HasBanner && _tactics.BannerBearer(uid) is { } bearer)
                {
                    center = bearer;
                    point = _transform.GetMapCoordinates(bearer);
                    size += _tactics.BannerBonus(uid);
                    bannerFeet = Math.Max(bannerFeet, size);
                }
                else if (!sizes.Contains(size))
                    sizes.Add(size);

                var key = (size, effect.Affects, center);
                if (held != key)
                {
                    var filter = effect.Affects == CFAuraAffects.Allies ? CFTargetFilter.Allies : CFTargetFilter.Enemies;
                    Collect(uid, size, point, filter, list.List);
                    held = key;
                }

                foreach (var other in list.List)
                {
                    current.Add(other);
                }

                if (effect.IncludeSelf && effect.Affects == CFAuraAffects.Allies
                    && point.MapId == origin.MapId && (point.Position - origin.Position).Length() <= Radius(size))
                    current.Add(uid);
            }

            foreach (var target in inside)
            {
                if (!current.Contains(target))
                    Leave(uid, effect, index, target);
            }

            foreach (var target in current)
            {
                if (!inside.Contains(target))
                    Enter(uid, effect, index, target);

                if (effect.KeepsFrightened && _conditions.Frightened(target) > 0)
                    _conditions.Ensure(target).FrightenedFloorUntil = now + FloorLasts;

                if (effect.EasesFrightened && ease)
                    _conditions.ReduceFrightened(target, 1);
            }

            aura.Inside[index] = current;
            aura.Spare = inside;
        }

        if (ease)
            aura.NextEase = now + EaseEvery;

        sizes.Sort();
        var active = sizes.Count > 0 || bannerFeet > 0;
        if (aura.Active != active || aura.CarriedBannerFeet != bannerFeet || !SameSizes(aura.ActiveSizes, sizes))
        {
            aura.CarriedBannerFeet = bannerFeet;
            aura.Active = active;
            aura.ActiveSizes = new List<int>(sizes);
            Dirty(uid, aura);
        }
    }

    private static bool SameSizes(List<int> a, List<int> b)
    {
        if (a.Count != b.Count)
            return false;

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }

        return true;
    }

    private bool NeedsMet(EntityUid uid, CFAuraComponent aura, CFAuraEffect effect)
    {
        return effect.Needs switch
        {
            CFAuraNeeds.SpiritShields => _timing.CurTime < aura.SpiritShieldsUntil && _shields.TryGetRaisedShield(uid, out _),
            CFAuraNeeds.HoldingRegalia => _implements.IsHolding(uid, CFImplementKind.Regalia),
            CFAuraNeeds.HoldingLantern => _implements.IsHolding(uid, CFImplementKind.Lantern),
            CFAuraNeeds.HasBanner => _tactics.HasBanner(uid),
            CFAuraNeeds.Immanence => _ikons.IsEmpowered(uid, effect.Ikon),
            CFAuraNeeds.Composition => aura.Composition == effect.Composition && _timing.CurTime < aura.CompositionUntil,
            CFAuraNeeds.Stance => CompOrNull<CFActiveStanceComponent>(uid)?.Stance?.Id == effect.Stance,
            CFAuraNeeds.MediumOrHeavyArmor => _armor.TryGetWornArmor(uid, out var armor) && armor.Comp.Category is CFArmorCategory.Medium or CFArmorCategory.Heavy,
            _ => true,
        };
    }

    /// <summary>
    /// How far an emanation of this size reaches from its owner's centre, in tiles: the size, plus the half of the owner's
    /// own square. The client draws its border at the same distance, so the line shows exactly who is inside.
    /// </summary>
    public static float Radius(int sizeFeet)
    {
        return Math.Max(1f, sizeFeet / CFAreaGrid.FeetPerTile) + 0.5f;
    }

    /// <summary>
    /// The living creatures whose centre is inside the circle. A circle around where the owner really stands, not the
    /// tiles, so the aura moves smoothly with its owner.
    /// </summary>
    private void Collect(EntityUid uid, int sizeFeet, MapCoordinates origin, CFTargetFilter filter, List<EntityUid> found)
    {
        found.Clear();
        using var near = _nearby.Rent();
        _space.GetEntitiesInRadius(origin, Radius(sizeFeet), near.List);
        foreach (var (other, _) in near.List)
        {
            if (_effects.PassesFilter(uid, other, filter, selfAllowed: false))
                found.Add(other);
        }
    }

    private bool Inside(MapCoordinates center, EntityUid creature, float radius)
    {
        var at = _transform.GetMapCoordinates(creature);
        return HasComp<MobStateComponent>(creature)
               && at.MapId == center.MapId
               && (at.Position - center.Position).LengthSquared() <= radius * radius;
    }

    private void Enter(EntityUid owner, CFAuraEffect effect, int index, EntityUid target)
    {
        if (effect.Stat is { } stat)
            _bonuses.AddPermanentBonus(target, stat, effect.Type, effect.Value, effect.Trait, effect.Skill, source: Source(owner, index));

        if (effect.RetaliateDie > 0 && effect.RetaliateType is { } type)
        {
            var retaliation = EnsureComp<CFAuraRetaliationComponent>(target);
            retaliation.AuraOwner = owner;
            retaliation.Die = effect.RetaliateDie;
            retaliation.DamageType = type;
        }

        if (effect.DifficultTerrain)
            _terrain.SetHampered(target, owner, true);
    }

    private void Leave(EntityUid owner, CFAuraEffect effect, int index, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return;

        if (effect.Stat != null)
            _bonuses.RemoveBonusesFrom(target, Source(owner, index));

        if (effect.RetaliateDie > 0 && CompOrNull<CFAuraRetaliationComponent>(target)?.AuraOwner == owner)
            RemComp<CFAuraRetaliationComponent>(target);

        if (effect.DifficultTerrain)
            _terrain.SetHampered(target, owner, false);
    }

    /// <summary>Every bonus an aura gives has a source starting with this.</summary>
    public const string SourcePrefix = "aura:";

    /// <summary>True for a bonus given by an aura, which the HUD shows with the spells' bonuses.</summary>
    public static bool IsAuraSource(string? source)
    {
        return source != null && source.StartsWith(SourcePrefix, StringComparison.Ordinal);
    }

    private static string Source(EntityUid owner, int index)
    {
        return $"{SourcePrefix}{owner}:{index}";
    }
}
