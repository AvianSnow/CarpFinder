using System.Linq;
using System.Numerics;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.GOAP;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Mobs.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Surfaces;

/// <summary>
/// What an element does to the floor it touches, after Baldur's Gate 3. Fire burns grease and thaws ice, cold freezes
/// water and blood, and electricity runs through them. <see cref="CFSurfaceLiquidPrototype"/> says which liquid does what.
/// Everything that deals such damage gets here by itself: an area through <see cref="CFAreaFillSystem"/>, a hit through
/// <see cref="CFDamagedEvent"/>, a bomb where it breaks. What a surface does to creatures is in the Contact part.
/// Server only.
/// </summary>
public sealed partial class CFSurfaceReactionSystem : EntitySystem
{
    /// <summary>Less of a liquid than this is a stain: it neither hurts, trips, burns nor conducts.</summary>
    public const float LeastUnits = 5f;

    /// <summary>How many puddles one shock can run through.</summary>
    private const int MostConducted = 25;

    private const float FireSecondsPerUnit = 0.4f;
    private const float LeastFireSeconds = 6f;
    private const float MostFireSeconds = 18f;

    private static readonly TimeSpan ElectrifiedLasts = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan BlastDelay = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan IceLasts = TimeSpan.FromSeconds(60);

    private static readonly EntProtoId Fire = "CFSurfaceFire";
    private static readonly EntProtoId Sparks = "CFSurfaceSparks";
    private static readonly EntProtoId Frost = "CFSurfaceFrost";

    private static readonly SoundSpecifier IgniteSound = new SoundPathSpecifier("/Audio/Effects/fire.ogg", AudioParams.Default.WithVolume(-4f).WithVariation(0.1f));
    private static readonly SoundSpecifier BlastSound = new SoundCollectionSpecifier("ExplosionSmall", AudioParams.Default.WithVolume(-4f).WithVariation(0.1f));
    private static readonly SoundSpecifier PutOutSound = new SoundPathSpecifier("/Audio/Effects/extinguish.ogg", AudioParams.Default.WithVolume(-6f).WithVariation(0.1f));
    private static readonly SoundSpecifier ShockSound = new SoundCollectionSpecifier("sparks", AudioParams.Default.WithVolume(-4f));
    private static readonly SoundSpecifier FreezeSound = new SoundCollectionSpecifier("GlassCrack", AudioParams.Default.WithVolume(-8f).WithVariation(0.1f));

    private static readonly Vector2i[] Sides =
    {
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    };

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>An element reaches this point, whoever or whatever brought it there.</summary>
    public void Touch(EntityCoordinates at, string? damageType, EntityUid? cause)
    {
        if (!_net.IsServer || !IsElement(damageType) || !TryTile(at, out var grid, out var tile))
            return;

        Touch(grid, tile, damageType, cause);
    }

    /// <summary>The same for the tile and those round it, as far as a bomb splashes. It does not go through walls.</summary>
    public void TouchAround(EntityCoordinates at, string? damageType, EntityUid? cause, int tiles = 1)
    {
        if (!_net.IsServer || !IsElement(damageType) || !TryTile(at, out var grid, out var center))
            return;

        var from = _transform.ToMapCoordinates(_maps.GridTileToLocal(grid, grid.Comp, center));
        var range = tiles + 0.5f;
        for (var x = -tiles; x <= tiles; x++)
        {
            for (var y = -tiles; y <= tiles; y++)
            {
                var tile = center + new Vector2i(x, y);
                var to = _transform.ToMapCoordinates(_maps.GridTileToLocal(grid, grid.Comp, tile));
                if (tile == center || _interaction.InRangeUnobstructed(from, to, range))
                    Touch(grid, tile, damageType, cause);
            }
        }
    }

    /// <summary>An element touches a tile: what lies there burns, freezes, thaws or carries the shock.</summary>
    /// <param name="cause">Who did it. What the surface then kills is theirs.</param>
    public void Touch(Entity<MapGridComponent> grid, Vector2i tile, string? damageType, EntityUid? cause)
    {
        if (!_net.IsServer)
            return;

        switch (damageType)
        {
            case "Fire":
                Heat(grid, tile, cause);
                Flash(grid, tile, cause);
                break;
            case "Cold":
                PutOut(grid, tile);
                Freeze(grid, tile);
                Condense(grid, tile);
                break;
            case "Electricity":
                Electrify(grid, tile, cause);
                break;
        }
    }

    private static bool IsElement(string? damageType)
    {
        return damageType is "Fire" or "Cold" or "Electricity";
    }

    /// <summary>Whatever hurts a creature with an element also reaches the floor under it. Its own burning clothes do not.</summary>
    [SubscribeLocalEvent]
    private void OnDamaged(Entity<MobStateComponent> ent, ref CFDamagedEvent args)
    {
        // A surface that set itself off again through whoever it hurt would never end.
        if (args.Persistent || _acting)
            return;

        Touch(Transform(ent).Coordinates, args.DamageType, args.Source);
    }

    private void Heat(Entity<MapGridComponent> grid, Vector2i tile, EntityUid? cause)
    {
        if (!TryPuddle(grid, tile, out var puddle))
            return;

        var thawed = Thaw(puddle);

        var fuel = Sum(puddle, liquid => liquid.Burns);
        var water = Sum(puddle, liquid => liquid.Quenches);
        if (fuel < LeastUnits || water > fuel)
        {
            // Ice only melts this time.
            if (!thawed)
                Boil(grid, tile, puddle);

            return;
        }

        var now = _timing.CurTime;
        var until = now + TimeSpan.FromSeconds(Math.Clamp(fuel * FireSecondsPerUnit, LeastFireSeconds, MostFireSeconds));
        var blast = BlastIn(puddle);
        if (TryFire(grid, tile, out var burning))
        {
            if (blast != null)
            {
                burning.Comp.Blast = blast;
                burning.Comp.BlastAt = now + BlastDelay;
            }

            burning.Comp.Until = TimeSpan.FromTicks(Math.Max(burning.Comp.Until.Ticks, until.Ticks));
            burning.Comp.WaterAtStart = water;
        }
        else
        {
            var center = _maps.GridTileToLocal(grid, grid.Comp, tile);
            var uid = SpawnAttachedTo(Fire, center);
            var fire = EnsureComp<CFSurfaceFireComponent>(uid);
            fire.Until = until;
            fire.Cause = cause;
            fire.WaterAtStart = water;
            fire.Blast = blast;
            fire.BlastAt = now + BlastDelay;
            GiveRound(grid, tile, FireKind);
            _audio.PlayPvs(IgniteSound, center);
        }

        Change(puddle, liquid => liquid.Burns, _ => null);
    }

    /// <summary>The liquid in a puddle that goes off in fire, the most violent if there are several.</summary>
    private ProtoId<CFSurfaceLiquidPrototype>? BlastIn(EntityUid puddle)
    {
        if (!TrySolution(puddle, out _, out var solution))
            return null;

        CFSurfaceLiquidPrototype? worst = null;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (quantity.Float() >= LeastUnits
                && _prototypes.TryIndex<CFSurfaceLiquidPrototype>(reagent.Prototype, out var liquid)
                && liquid.Blast is { } blast
                && (worst?.Blast is not { } other || blast.Dice > other.Dice))
            {
                worst = liquid;
            }
        }

        return worst?.ID;
    }

    /// <summary>The flames on a tile go out. True if there were any.</summary>
    public bool PutOut(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_net.IsServer || !TryFire(grid, tile, out var fire))
            return false;

        PutOut(fire);
        return true;
    }

    public void PutOut(Entity<CFSurfaceFireComponent> fire)
    {
        if (TerminatingOrDeleted(fire))
            return;

        _audio.PlayPvs(PutOutSound, Transform(fire).Coordinates);
        // At once, so a tile put out and lit again in one tick is not left with a fire that is on its way out.
        Del(fire);
    }

    private void Freeze(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!TryPuddle(grid, tile, out var puddle) || !Change(puddle, liquid => liquid.FreezesInto != null, liquid => liquid.FreezesInto))
            return;

        var frozen = EnsureComp<CFFrozenSurfaceComponent>(puddle);
        frozen.MeltsAt = _timing.CurTime + IceLasts;
        frozen.Visual ??= SpawnAttachedTo(Frost, new EntityCoordinates(puddle, Vector2.Zero));
        _audio.PlayPvs(FreezeSound, Transform(puddle).Coordinates);
        NotePuddle(puddle);
    }

    /// <summary>True if there was ice to melt.</summary>
    private bool Thaw(EntityUid puddle)
    {
        var melted = Change(puddle, liquid => liquid.MeltsInto != null, liquid => liquid.MeltsInto);
        if (!TryComp(puddle, out CFFrozenSurfaceComponent? frozen))
            return melted;

        QueueDel(frozen.Visual);
        RemComp(puddle, frozen);
        return melted;
    }

    /// <summary>The shock runs from puddle to puddle, side to side, as far as there is water or blood to carry it.</summary>
    private void Electrify(Entity<MapGridComponent> grid, Vector2i tile, EntityUid? cause)
    {
        if (!Conducts(grid, tile, out _))
            return;

        _audio.PlayPvs(ShockSound, _maps.GridTileToLocal(grid, grid.Comp, tile));
        var until = _timing.CurTime + ElectrifiedLasts;
        var seen = new HashSet<Vector2i> { tile };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(tile);
        var reached = 0;
        while (reached < MostConducted && queue.TryDequeue(out var next))
        {
            if (!Conducts(grid, next, out var puddle))
                continue;

            reached++;
            if (!HasComp<CFElectrifiedSurfaceComponent>(puddle))
                GiveRound(grid, next, ShockKind);

            var live = EnsureComp<CFElectrifiedSurfaceComponent>(puddle);
            live.Until = until;
            live.Cause = cause;
            live.Visual ??= SpawnAttachedTo(Sparks, new EntityCoordinates(puddle, Vector2.Zero));
            RefreshDanger(puddle);

            foreach (var side in Sides)
            {
                if (seen.Add(next + side))
                    queue.Enqueue(next + side);
            }
        }
    }

    private void EndShock(Entity<CFElectrifiedSurfaceComponent> puddle)
    {
        QueueDel(puddle.Comp.Visual);
        RemComp(puddle, puddle.Comp);
        RefreshDanger(puddle);
    }

    private bool Conducts(Entity<MapGridComponent> grid, Vector2i tile, out EntityUid puddle)
    {
        return TryPuddle(grid, tile, out puddle) && Sum(puddle, liquid => liquid.Conducts) >= LeastUnits;
    }

    /// <summary>
    /// A puddle's liquid has changed: works out again what it does to creatures, and lets new water put a fire out.
    /// <c>CFSmashPotionSystem</c> has the one listener a puddle allows, and calls this.
    /// </summary>
    public void NotePuddle(EntityUid puddle)
    {
        if (!_net.IsServer || TerminatingOrDeleted(puddle) || !TrySolution(puddle, out _, out var solution))
            return;

        if (TryTile(Transform(puddle).Coordinates, out var grid, out var tile))
        {
            if (TryFire(grid, tile, out var fire) && Sum(solution, liquid => liquid.Quenches) >= fire.Comp.WaterAtStart + LeastUnits)
            {
                PutOut(fire);
                foreach (var (reagent, quantity) in solution.Contents)
                {
                    if (quantity.Float() < LeastUnits
                        || !_prototypes.TryIndex<CFSurfaceLiquidPrototype>(reagent.Prototype, out var liquid)
                        || liquid.BoilsInto is not { } steam)
                    {
                        continue;
                    }

                    Release(grid, tile, steam);
                    break;
                }
            }

            NoteLiquids(puddle, solution, grid, tile);
        }

        if (TryComp(puddle, out CFElectrifiedSurfaceComponent? live) && Sum(solution, liquid => liquid.Conducts) < LeastUnits)
            EndShock((puddle, live));

        RefreshDanger(puddle);
    }

    private void NoteLiquids(EntityUid puddle, Solution solution, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var acting = new List<ProtoId<CFSurfaceLiquidPrototype>>();
        foreach (var (reagent, _) in solution.Contents)
        {
            if (_prototypes.TryIndex<CFSurfaceLiquidPrototype>(reagent.Prototype, out var liquid)
                && (liquid.Slick || liquid.SlowFeet > 0 || liquid.Damage != null)
                && !acting.Contains(liquid.ID)
                && solution.GetTotalPrototypeQuantity(reagent.Prototype).Float() >= LeastUnits)
            {
                acting.Add(liquid.ID);
            }
        }

        if (acting.Count == 0)
        {
            RemComp<CFHarmfulSurfaceComponent>(puddle);
            return;
        }

        var harmful = EnsureComp<CFHarmfulSurfaceComponent>(puddle);
        foreach (var liquid in acting)
        {
            if (harmful.Liquids.Contains(liquid))
                continue;

            foreach (var kind in KindsOf(_prototypes.Index(liquid)))
            {
                GiveRound(grid, tile, kind);
            }
        }

        harmful.Liquids = acting;
    }

    /// <summary>Monsters with sense walk round a puddle that hurts or clings. Ice and grease they risk.</summary>
    private void RefreshDanger(EntityUid puddle)
    {
        var hurts = HasComp<CFElectrifiedSurfaceComponent>(puddle)
            || TryComp(puddle, out CFHarmfulSurfaceComponent? harmful) && harmful.Liquids.Any(liquid => _prototypes.Index(liquid) is { Damage: not null } or { SlowFeet: > 0 });
        if (hurts)
            EnsureComp<CFDangerousTileComponent>(puddle).Temporary = true;
        else
            RemComp<CFDangerousTileComponent>(puddle);
    }

    /// <summary>
    /// Turns some of a puddle's liquids into others, keeping whose blood it was. Null takes the liquid away. One change
    /// for the puddle, so it is never empty on the way. True if there was anything to turn.
    /// </summary>
    private bool Change(EntityUid puddle, Func<CFSurfaceLiquidPrototype, bool> which, Func<CFSurfaceLiquidPrototype, ProtoId<ReagentPrototype>?> into)
    {
        if (!TrySolution(puddle, out var soln, out var solution))
            return false;

        var changed = false;
        foreach (var quantity in solution.Contents.ToArray())
        {
            if (!_prototypes.TryIndex<CFSurfaceLiquidPrototype>(quantity.Reagent.Prototype, out var liquid) || !which(liquid))
                continue;

            changed = true;
            solution.RemoveReagent(quantity);
            if (into(liquid) is { } result)
                solution.AddReagent(new ReagentId(result, quantity.Reagent.Data), quantity.Quantity);
        }

        if (changed)
            _solutions.UpdateChemicals(soln);

        return changed;
    }

    private float Sum(EntityUid puddle, Func<CFSurfaceLiquidPrototype, bool> which)
    {
        return TrySolution(puddle, out _, out var solution) ? Sum(solution, which) : 0f;
    }

    private float Sum(Solution solution, Func<CFSurfaceLiquidPrototype, bool> which)
    {
        var total = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (_prototypes.TryIndex<CFSurfaceLiquidPrototype>(reagent.Prototype, out var liquid) && which(liquid))
                total += quantity;
        }

        return total.Float();
    }

    private bool TrySolution(EntityUid puddle, out Entity<SolutionComponent> soln, out Solution solution)
    {
        soln = default;
        solution = default!;
        if (!TryComp(puddle, out PuddleComponent? comp)
            || !_solutions.TryGetSolution(puddle, comp.SolutionName, out var found, out var contents))
        {
            return false;
        }

        soln = found.Value;
        solution = contents;
        return true;
    }

    private bool TryPuddle(Entity<MapGridComponent> grid, Vector2i tile, out EntityUid puddle)
    {
        var anchored = _maps.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!HasComp<PuddleComponent>(uid) || TerminatingOrDeleted(uid.Value))
                continue;

            puddle = uid.Value;
            return true;
        }

        puddle = default;
        return false;
    }

    private bool TryFire(Entity<MapGridComponent> grid, Vector2i tile, out Entity<CFSurfaceFireComponent> fire)
    {
        var anchored = _maps.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!TryComp(uid, out CFSurfaceFireComponent? comp) || TerminatingOrDeleted(uid.Value))
                continue;

            fire = (uid.Value, comp);
            return true;
        }

        fire = default;
        return false;
    }

    private bool TryTile(EntityCoordinates at, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        if (!at.IsValid(EntityManager) || _transform.GetGrid(at) is not { } uid || !TryComp(uid, out MapGridComponent? comp))
            return false;

        grid = (uid, comp);
        tile = _maps.TileIndicesFor(uid, comp, at);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnExamineShock(Entity<CFElectrifiedSurfaceComponent> puddle, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-surface-examine-electrified"));
    }

    [SubscribeLocalEvent]
    private void OnExamineIce(Entity<CFFrozenSurfaceComponent> puddle, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cf-surface-examine-frozen"));
    }
}
