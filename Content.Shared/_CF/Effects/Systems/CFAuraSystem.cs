using Content.Shared.CF.Algorithms;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Cover;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects.Areas;
using Content.Shared.CF.Factions;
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
/// Runs auras. It visits only creatures that have one, a few times a second. Each visit asks the area lookup once who
/// stands within the widest effect working then (once more for a banner an animal carries), works out once which side
/// each of them is on, and gives every effect those near enough, so the cost follows the number of auras and the
/// creatures near them, not the number of effects. A bonus goes on when a creature enters and comes off when it leaves.
/// Real time has no turns, so "at the end of your turn" is every 6 seconds.
/// <para>
/// Every effect is a <see cref="CFAuraEntry"/> with an id, so one source's effects can be taken away again
/// (<see cref="Remove"/>) and one can end by itself (<see cref="CFAuraEntry.Until"/>).
/// </para>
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
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFCounteractSystem _counteract = default!;
    [Dependency] private CFCoverSystem _cover = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFShieldSystem _shields = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private CFTacticSystem _tactics = default!;
    [Dependency] private CFIkonSystem _ikons = default!;
    [Dependency] private CFStanceSystem _stances = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    [Dependency] private CFSpatialQuerySystem _space = default!;

    /// <summary>A creature near an aura: how far from its centre, and whether its owner could harm it.</summary>
    private struct Candidate
    {
        public EntityUid Uid;
        public float DistanceSquared;
        public bool Enemy;
    }

    private readonly CFBufferPool<Entity<MobStateComponent>> _nearby = new();
    private readonly CFBufferPool<Candidate> _candidates = new();
    private readonly CFBufferPool<CFAuraEntry> _entries = new();
    private readonly CFBufferPool<EntityUid> _uids = new();
    private readonly CFBufferPool<int> _ints = new();

    #region Entries

    /// <summary>Every effect running in the aura, those of its prototype included.</summary>
    public List<CFAuraEntry> Entries(CFAuraComponent aura)
    {
        if (aura.Seeded)
            return aura.Entries;

        aura.Seeded = true;
        foreach (var effect in aura.Effects)
        {
            aura.Entries.Add(new CFAuraEntry { Id = $"own:{aura.NextId++}", Effect = effect });
        }

        return aura.Entries;
    }

    /// <param name="sizeFeet">A larger emanation than the aura has. 0 leaves it alone.</param>
    /// <param name="source">What adds them, such as <c>feat:CFAuraofCourage</c>, for <see cref="Remove"/>.</param>
    public void Add(EntityUid uid, IEnumerable<CFAuraEffect> effects, int sizeFeet = 0, string? source = null)
    {
        var aura = EnsureComp<CFAuraComponent>(uid);
        var entries = Entries(aura);
        foreach (var effect in effects)
        {
            entries.Add(new CFAuraEntry { Id = $"{source ?? "added"}:{aura.NextId++}", Effect = effect });
        }

        aura.SizeFeet = Math.Max(aura.SizeFeet, sizeFeet);
        Dirty(uid, aura);
    }

    /// <summary>
    /// Takes away every effect <paramref name="source"/> added, ending it on everyone inside. False if it had none.
    /// </summary>
    public bool Remove(EntityUid uid, string source)
    {
        if (!TryComp(uid, out CFAuraComponent? aura))
            return false;

        var entries = Entries(aura);
        var removed = false;
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (!From(entry.Id, source))
                continue;

            entries.RemoveAt(i);
            End(uid, entry);
            removed = true;
        }

        if (removed && _net.IsServer)
            Refresh(uid, aura);

        return removed;
    }

    /// <summary>Whether an entry's id is one <paramref name="source"/> made: the source, or the source and a number.</summary>
    private static bool From(string id, string source)
    {
        if (!id.StartsWith(source, StringComparison.Ordinal))
            return false;

        if (id.Length == source.Length)
            return true;

        if (id[source.Length] != ':' || id.Length == source.Length + 1)
            return false;

        for (var i = source.Length + 1; i < id.Length; i++)
        {
            if (id[i] < '0' || id[i] > '9')
                return false;
        }

        return true;
    }

    /// <summary>
    /// An emanation spell that stays (<see cref="CFAreaEffectComponent.FollowsSeconds"/>): for that long it is part of
    /// the caster's aura. Casting it again starts it over. Returns how many it reached at once.
    /// </summary>
    public int Emanate(EntityUid caster, EntityUid spell, CFAuraAffects affects, int sizeFeet, bool includeSelf, float seconds)
    {
        if (!_net.IsServer)
            return 0;

        var aura = EnsureComp<CFAuraComponent>(caster);
        var entries = Entries(aura);
        var key = _counteract.KeyOf(spell, caster);
        var id = $"emanation:{key ?? spell.ToString()}";
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var old = entries[i];
            if (old.Id != id)
                continue;

            entries.RemoveAt(i);
            End(caster, old);
        }

        var entry = new CFAuraEntry
        {
            Id = id,
            Effect = new CFAuraEffect { Affects = affects, SizeFeet = sizeFeet, IncludeSelf = includeSelf },
            Until = _timing.CurTime + TimeSpan.FromSeconds(seconds),
            Spell = spell,
            SpellKey = key,
            Resolved = new Dictionary<EntityUid, bool>(),
        };
        entries.Add(entry);

        // The caster carries the spell, so a counteract aimed at the caster has it to end, whoever it works on.
        if (key != null)
        {
            var args = _effects.BuildArgs(spell, caster, caster, Transform(caster).Coordinates, CompOrNull<CFCheckComponent>(spell), out _);
            _counteract.Note(args, caster, seconds);
        }

        Refresh(caster, aura);
        return entry.Inside.Count;
    }

    /// <summary>A counteract that ends a spell on its caster ends the emanation the caster carries.</summary>
    [SubscribeLocalEvent]
    private void OnDispelled(Entity<CFAuraComponent> ent, ref CFSpellDispelledEvent args)
    {
        var entries = Entries(ent.Comp);
        var removed = false;
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.SpellKey != args.Key)
                continue;

            entries.RemoveAt(i);
            End(ent, entry);
            removed = true;
        }

        if (removed && _net.IsServer)
            Refresh(ent, ent.Comp);
    }

    /// <summary>Checks the aura now, not at its next turn. For a test, and for a change that should show at once.</summary>
    public void RefreshNow(EntityUid uid)
    {
        if (_net.IsServer && TryComp(uid, out CFAuraComponent? aura))
            Refresh(uid, aura);
    }

    #endregion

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
    /// the same one. Another composition the creature was performing ends and its effects leave the aura, as only one
    /// runs at a time. This one's effects stay in the aura after it runs out, switched off, so playing an instrument
    /// can start it again with no effects given.
    /// </summary>
    public void Compose(EntityUid uid, string id, IEnumerable<CFAuraEffect> effects, TimeSpan lasts)
    {
        var aura = EnsureComp<CFAuraComponent>(uid);
        var entries = Entries(aura);
        if (!HasComposition(entries, id))
        {
            var added = false;
            foreach (var effect in effects)
            {
                if (!added)
                {
                    added = true;
                    DropCompositions(uid, entries);
                }

                effect.Needs = CFAuraNeeds.Composition;
                effect.Composition = id;
                entries.Add(new CFAuraEntry { Id = $"{CompositionSource}:{id}:{aura.NextId++}", Effect = effect });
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

    /// <summary>What a composition's entries are filed under, before its own id.</summary>
    private const string CompositionSource = "composition";

    /// <summary>The compositions performed before leave the aura, so it holds one composition's effects at most.</summary>
    private void DropCompositions(EntityUid uid, List<CFAuraEntry> entries)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.Effect.Needs != CFAuraNeeds.Composition)
                continue;

            entries.RemoveAt(i);
            End(uid, entry);
        }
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

    private static bool HasComposition(List<CFAuraEntry> entries, string id)
    {
        foreach (var entry in entries)
        {
            if (entry.Effect.Needs == CFAuraNeeds.Composition && entry.Effect.Composition == id)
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
        using var all = _entries.Rent();
        all.List.AddRange(ent.Comp.Entries);
        ent.Comp.Entries.Clear();
        foreach (var entry in all.List)
        {
            End(ent, entry);
        }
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
        // An effect run from here can lead back here, as a spell that raises the shields would.
        if (aura.Refreshing)
            return;

        aura.Refreshing = true;
        try
        {
            Check(uid, aura);
        }
        finally
        {
            aura.Refreshing = false;
        }
    }

    private void Check(EntityUid uid, CFAuraComponent aura)
    {
        var now = _timing.CurTime;
        var live = Entries(aura);

        // What has run its time ends around everyone in it.
        for (var i = live.Count - 1; i >= 0; i--)
        {
            var old = live[i];
            if (now < old.Until)
                continue;

            live.RemoveAt(i);
            End(uid, old);
        }

        var alive = _mobState.IsAlive(uid);
        var origin = _transform.GetMapCoordinates(uid);
        var ease = now >= aura.NextEase;

        // An effect run below may add to the aura or take from it, so the rest of this goes by what is in it now.
        using var entries = _entries.Rent();
        entries.List.AddRange(live);

        // Which effects work now and how far each reaches: 0 for one that is off, below 0 for one around a carried banner.
        using var sizes = _ints.Rent();
        using var allies = _ints.Rent();
        using var enemies = _ints.Rent();
        EntityUid? bearer = null;
        var ownFeet = 0;
        var bannerFeet = 0;
        foreach (var entry in entries.List)
        {
            var effect = entry.Effect;
            var size = 0;
            if (alive && NeedsMet(uid, aura, effect))
            {
                size = effect.SizeFeet > 0 ? effect.SizeFeet : aura.SizeFeet;
                if (effect.Needs == CFAuraNeeds.HoldingLantern && HasComp<CFLanternAdeptComponent>(uid))
                    size = CFLanternSystem.AdeptFeet;

                if (effect.Needs == CFAuraNeeds.HasBanner && _tactics.BannerBearer(uid) is { } pet)
                {
                    bearer = pet;
                    size += _tactics.BannerBonus(uid);
                    bannerFeet = Math.Max(bannerFeet, size);
                    size = -size;
                }
                else
                {
                    ownFeet = Math.Max(ownFeet, size);
                    var ring = effect.Affects == CFAuraAffects.Enemies ? enemies.List : allies.List;
                    if (effect.Ring && !ring.Contains(size))
                        ring.Add(size);
                }
            }

            sizes.List.Add(size);
        }

        // One lookup for each centre, as wide as the widest effect around it.
        using var own = _candidates.Rent();
        using var carried = _candidates.Rent();
        var bannerPoint = origin;
        if (ownFeet > 0)
            Gather(uid, origin, ownFeet, own.List);

        if (bearer is { } carrier)
        {
            bannerPoint = _transform.GetMapCoordinates(carrier);
            Gather(uid, bannerPoint, bannerFeet, carried.List);
        }

        using var changed = _uids.Rent();
        for (var index = 0; index < entries.List.Count; index++)
        {
            var entry = entries.List[index];
            if (entry.Ended)
                continue;

            var effect = entry.Effect;
            var size = sizes.List[index];

            // Swapped with the old set at the end, so a quiet aura makes no garbage.
            var current = aura.Spare;
            current.Clear();
            if (size != 0)
            {
                var banner = size < 0;
                var reach = Radius(Math.Abs(size));
                reach *= reach;
                var harms = effect.Affects == CFAuraAffects.Enemies;
                var point = banner ? bannerPoint : origin;
                foreach (var candidate in banner ? carried.List : own.List)
                {
                    if (candidate.Enemy == harms
                        && candidate.DistanceSquared <= reach
                        && (!effect.NeedsSight || Sees(uid, origin, candidate.Uid)))
                    {
                        current.Add(candidate.Uid);
                    }
                }

                if (effect.IncludeSelf && !harms
                    && point.MapId == origin.MapId && (point.Position - origin.Position).LengthSquared() <= reach)
                    current.Add(uid);
            }

            var inside = entry.Inside;
            entry.Inside = current;
            aura.Spare = inside;

            changed.List.Clear();
            foreach (var target in inside)
            {
                if (!current.Contains(target))
                    changed.List.Add(target);
            }

            foreach (var target in changed.List)
            {
                Leave(uid, entry, target);
            }

            changed.List.Clear();
            foreach (var target in current)
            {
                if (!inside.Contains(target))
                    changed.List.Add(target);
            }

            foreach (var target in changed.List)
            {
                Enter(uid, entry, target, origin, now);
            }

            var pulse = size != 0 && effect.Pulse.Count > 0 && now >= entry.NextPulse;
            if (pulse)
                entry.NextPulse = now + TimeSpan.FromSeconds(Math.Max(0.25f, effect.PulseSeconds));

            if (!pulse && !effect.KeepsFrightened && !(effect.EasesFrightened && ease))
                continue;

            changed.List.Clear();
            changed.List.AddRange(current);
            foreach (var target in changed.List)
            {
                if (effect.KeepsFrightened && _conditions.Frightened(target) > 0)
                    _conditions.Ensure(target).FrightenedFloorUntil = now + FloorLasts;

                if (effect.EasesFrightened && ease)
                    _conditions.ReduceFrightened(target, 1);

                if (pulse)
                    Run(uid, effect, effect.Pulse, target);
            }
        }

        if (ease)
            aura.NextEase = now + EaseEvery;

        allies.List.Sort();
        enemies.List.Sort();
        var active = allies.List.Count > 0 || enemies.List.Count > 0 || bannerFeet > 0;
        if (aura.Active != active || aura.CarriedBannerFeet != bannerFeet
            || !SameSizes(aura.AllySizes, allies.List) || !SameSizes(aura.EnemySizes, enemies.List))
        {
            aura.CarriedBannerFeet = bannerFeet;
            aura.Active = active;
            aura.AllySizes = new List<int>(allies.List);
            aura.EnemySizes = new List<int>(enemies.List);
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
    /// The living creatures whose centre is within an emanation of this size, but for the owner: how far each is from the
    /// centre and which side it is on. A circle around where the centre really is, not the tiles, so the aura moves
    /// smoothly with its owner.
    /// </summary>
    private void Gather(EntityUid owner, MapCoordinates center, int sizeFeet, List<Candidate> found)
    {
        found.Clear();
        using var near = _nearby.Rent();
        _space.GetEntitiesInRadius(center, Radius(sizeFeet), near.List);
        foreach (var (other, mob) in near.List)
        {
            // A mirror image is its owner a second time: an aura reaches them where they stand.
            if (other == owner || _mobState.IsDead(other, mob)
                || HasComp<Content.Shared.CF.Classes.CFMirrorImageComponent>(other))
                continue;

            found.Add(new Candidate
            {
                Uid = other,
                DistanceSquared = (_transform.GetWorldPosition(other) - center.Position).LengthSquared(),
                Enemy = _factions.CanHarm(owner, other),
            });
        }
    }

    /// <summary>The creature can make the owner out, and nothing solid stands between them.</summary>
    private bool Sees(EntityUid owner, MapCoordinates origin, EntityUid other)
    {
        return _stealth.Detection(owner, other) != CFDetection.Undetected
               && _cover.HasLineOfEffect(origin, _transform.GetMapCoordinates(other), owner, other);
    }

    private bool Inside(MapCoordinates center, EntityUid creature, float radius)
    {
        var at = _transform.GetMapCoordinates(creature);
        return HasComp<MobStateComponent>(creature)
               && at.MapId == center.MapId
               && (at.Position - center.Position).LengthSquared() <= radius * radius;
    }

    private void Enter(EntityUid owner, CFAuraEntry entry, EntityUid target, MapCoordinates origin, TimeSpan now)
    {
        var effect = entry.Effect;
        if (effect.Stat is { } stat)
            _bonuses.AddPermanentBonus(target, stat, effect.Type, effect.Value, effect.Trait, effect.Skill, source: Source(owner, entry), label: Label(entry));

        if (effect.Resistance is { } resistance)
        {
            _bonuses.AddSourcedResistance(target, Source(owner, entry), new CFActiveResistance
            {
                DamageType = resistance.DamageType,
                Amount = resistance.Amount,
            });
        }

        if (effect.RetaliateDie > 0 && effect.RetaliateType is { } type)
        {
            var retaliation = EnsureComp<CFAuraRetaliationComponent>(target);
            retaliation.AuraOwner = owner;
            retaliation.Die = effect.RetaliateDie;
            retaliation.DamageType = type;
        }

        if (effect.DifficultTerrain)
            _terrain.SetHampered(target, owner, true);

        if (entry.Spell is { } spell && !TerminatingOrDeleted(spell))
        {
            // One roll for one casting: whoever threw it off stays free of it, and whoever did not has it again.
            entry.Resolved ??= new Dictionary<EntityUid, bool>();
            if (!entry.Resolved.TryGetValue(target, out var landed))
                entry.Resolved[target] = _effects.ResolveTarget(spell, owner, target, origin);
            else if (landed)
                _effects.Reapply(spell, owner, target, true);
        }

        if (effect.OnEnter.Count == 0 || entry.Immune != null && entry.Immune.TryGetValue(target, out var until) && now < until)
            return;

        if (!Run(owner, effect, effect.OnEnter, target) || effect.ImmunitySeconds <= 0f)
            return;

        entry.Immune ??= new Dictionary<EntityUid, TimeSpan>();
        entry.Immune[target] = now + TimeSpan.FromSeconds(effect.ImmunitySeconds);
    }

    private void Leave(EntityUid owner, CFAuraEntry entry, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return;

        var effect = entry.Effect;
        if (effect.Stat != null)
            _bonuses.RemoveBonusesFrom(target, Source(owner, entry));

        if (effect.Resistance != null)
            _bonuses.RemoveResistancesFrom(target, Source(owner, entry));

        if (effect.RetaliateDie > 0 && CompOrNull<CFAuraRetaliationComponent>(target)?.AuraOwner == owner)
            RemComp<CFAuraRetaliationComponent>(target);

        if (effect.DifficultTerrain)
            _terrain.SetHampered(target, owner, false);

        if (entry.SpellKey is { } key)
            _counteract.EndFrom(target, key);

        Run(owner, effect, effect.OnLeave, target);
    }

    /// <summary>An effect that is over, or taken away, ends on everyone still inside it.</summary>
    private void End(EntityUid owner, CFAuraEntry entry)
    {
        entry.Ended = true;
        using var inside = _uids.Rent();
        inside.List.AddRange(entry.Inside);
        entry.Inside.Clear();
        foreach (var target in inside.List)
        {
            Leave(owner, entry, target);
        }
    }

    /// <summary>
    /// Runs one of an effect's lists on a creature, with the aura's owner as the user. False when nothing ran: the
    /// creature is immune to what the effect is, or the owner is going away.
    /// </summary>
    private bool Run(EntityUid uid, CFAuraEffect effect, List<CFEffect> list, EntityUid target)
    {
        if (list.Count == 0 || !_net.IsServer || TerminatingOrDeleted(uid) || TerminatingOrDeleted(target))
            return false;

        if (target != uid && effect.Traits.Count > 0 && _conditions.IsImmuneToTraits(target, effect.Traits))
            return false;

        var combat = CompOrNull<CFCombatantComponent>(uid);
        _effects.Run(list, new CFEffectArgs
        {
            User = uid,
            Source = uid,
            Target = target,
            Position = Transform(target).Coordinates,
            Traits = new HashSet<ProtoId<CFTraitPrototype>>(effect.Traits),
            Rank = CFCasting.CantripRank(combat?.Level ?? 1),
            Dc = CFCasting.ClassDc(_prototypes, combat, CompOrNull<CFAbilityScoreComponent>(uid)).Dc,
        });
        return true;
    }

    /// <summary>Every bonus an aura gives has a source starting with this.</summary>
    public const string SourcePrefix = "aura:";

    /// <summary>True for a bonus given by an aura, which the HUD shows with the spells' bonuses.</summary>
    public static bool IsAuraSource(string? source)
    {
        return source != null && source.StartsWith(SourcePrefix, StringComparison.Ordinal);
    }

    /// <summary>The spell or composition an entry is from, for the chat's Log.</summary>
    private string? Label(CFAuraEntry entry)
    {
        if (entry.Spell is { } spell && !TerminatingOrDeleted(spell))
            return MetaData(spell).EntityName;

        return entry.Effect.Composition.Length > 0
               && _prototypes.TryIndex<Content.Shared.CF.Character.CFSpellPrototype>(entry.Effect.Composition, out var composition)
            ? composition.Name
            : null;
    }

    private static string Source(EntityUid owner, CFAuraEntry entry)
    {
        return $"{SourcePrefix}{owner}:{entry.Id}";
    }
}
