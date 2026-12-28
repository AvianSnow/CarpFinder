using Content.Shared.CF.Character;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CF.Alchemy;

/// <summary>
/// Brews: which item each brewed reagent is when bottled, and what mixing one outside a cauldron costs. The recipes are
/// ordinary <c>reaction</c> prototypes in Recipes/Reactions/brews.yml, so they work in any vessel and on the floor.
/// </summary>
public sealed partial class CFBrewSystem : EntitySystem
{
    /// <summary>Units in one bottle, and what a broken flask spills.</summary>
    public static readonly FixedPoint2 Dose = FixedPoint2.New(15);

    /// <summary>The share of a brew that spoils outside a cauldron.</summary>
    public const float SpoiledShare = 1f / 3f;

    /// <summary>The share that spoils for someone with the brew's crafting feat, who also never causes a mishap.</summary>
    public const float SkilledSpoiledShare = 1f / 6f;

    /// <summary>How near a trained crafter steadies a mix nobody is known to have poured: arm's reach, for a spill.</summary>
    private const float SteadyRange = 2f;

    private const float MishapChance = 0.25f;
    private const int MishapDie = 4;
    private const float MishapRange = 1.2f;
    private const string MishapDamage = "Fire";

    private static readonly ProtoId<ReagentPrototype> Spoiled = "CFSpoiledBrew";
    private static readonly ProtoId<CFTraitPrototype> Alchemical = "Alchemical";
    private static readonly ProtoId<CFFeatPrototype> AlchemicalCrafting = "CFAlchemicalCrafting";
    private static readonly ProtoId<CFFeatPrototype> MagicalCrafting = "CFMagicalCrafting";

    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The bottled item of each brewed reagent. A cache of prototypes, not game state.</summary>
    private readonly Dictionary<ProtoId<ReagentPrototype>, (EntProtoId Item, int Level)> _bottles = new();

    public override void Initialize()
    {
        base.Initialize();
        CacheBottles();
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            CacheBottles();
    }

    private void CacheBottles()
    {
        _bottles.Clear();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            // A brew has its item's own id. A child of a potion pours out as its parent, and is not what a vial fills into.
            if (proto.Abstract || !proto.TryComp<CFBottledBrewComponent>(out var brew, Factory) || brew.Reagent.Id != proto.ID)
                continue;

            var level = proto.TryComp<CFItemComponent>(out var item, Factory) ? item.Level : 0;
            _bottles[brew.Reagent] = (proto.ID, level);
        }
    }

    /// <summary>The brew an empty vial would take from this liquid: the highest level one with a full dose.</summary>
    public bool TryFindDose(Solution solution, out ProtoId<ReagentPrototype> reagent, out EntProtoId item)
    {
        reagent = default;
        item = default;
        var best = int.MinValue;
        foreach (var (id, _) in solution.Contents)
        {
            if (!_bottles.TryGetValue(id.Prototype, out var bottle)
                || bottle.Level <= best
                || solution.GetTotalPrototypeQuantity(id.Prototype) < Dose)
            {
                continue;
            }

            best = bottle.Level;
            reagent = id.Prototype;
            item = bottle.Item;
        }

        return best != int.MinValue;
    }

    /// <summary>The healing a dose of this brew does, if it is a healing one.</summary>
    public bool TryGetHealing(ProtoId<ReagentPrototype> reagent, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CFHealConsumableComponent? heal)
    {
        heal = null;
        return _bottles.TryGetValue(reagent, out var bottle)
               && _prototypes.Index(bottle.Item).TryComp(out heal, Factory);
    }

    /// <summary>A brew came together in this solution. Outside a cauldron the next tick makes it pay for that.</summary>
    public void NoteBrewed(Entity<SolutionComponent> solution, ProtoId<ReagentPrototype> reagent, FixedPoint2 made)
    {
        if (!_net.IsServer)
            return;

        var owner = _solutions.GetSolutionOwner(solution);
        if (HasComp<CFCauldronComponent>(owner))
        {
            _popup.PopupEntity(Loc.GetString("cf-brew-done", ("result", _prototypes.Index(reagent).LocalizedName)), owner);
            return;
        }

        var unstable = EnsureComp<CFUnstableBrewComponent>(solution);
        unstable.Made[reagent] = unstable.Made.GetValueOrDefault(reagent) + made;
    }

    /// <summary>Raised on the vessel right after what was poured in has reacted.</summary>
    [SubscribeLocalEvent]
    private void OnPoured(Entity<CFUnstableBrewComponent> brew, ref SolutionTransferredEvent args)
    {
        brew.Comp.Mixer = args.User;
    }

    /// <summary>Whether whoever mixed this brew has its feat: Alchemical Crafting, or Magical Crafting for a magic potion.</summary>
    private bool IsSkilled(EntityUid source, EntityUid? mixer, ProtoId<ReagentPrototype> reagent)
    {
        if (!_bottles.TryGetValue(reagent, out var bottle))
            return false;

        var alchemical = _prototypes.Index(bottle.Item).TryComp<CFTraitComponent>(out var traits, Factory) && traits.HasTrait(Alchemical);
        var feat = alchemical ? AlchemicalCrafting : MagicalCrafting;
        if (mixer is { } known)
            return _features.HasFeat(known, feat);

        if (TerminatingOrDeleted(source))
            return false;

        var near = new HashSet<Entity<CFCharacterFeaturesComponent>>();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(source), SteadyRange, near);
        foreach (var crafter in near)
        {
            if (_mobState.IsAlive(crafter) && _features.HasFeat(crafter, feat))
                return true;
        }

        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        // Gathered first: spoiling a brew changes its solution, which can delete a puddle or start another reaction.
        var brews = new List<Entity<SolutionComponent, CFUnstableBrewComponent>>();
        var query = EntityQueryEnumerator<SolutionComponent, CFUnstableBrewComponent>();
        while (query.MoveNext(out var uid, out var solution, out var unstable))
        {
            brews.Add((uid, solution, unstable));
        }

        foreach (var (uid, solution, unstable) in brews)
        {
            RemComp(uid, unstable);
            var source = _solutions.GetSolutionOwner((uid, solution));
            if (!Spoil((uid, solution), source, unstable) && _random.Prob(MishapChance))
                Mishap(source);
        }
    }

    /// <summary>Spoils each brew's share. True when a trained hand made them all, so nothing can burst.</summary>
    private bool Spoil(Entity<SolutionComponent> soln, EntityUid source, CFUnstableBrewComponent brew)
    {
        var steady = true;
        var lost = FixedPoint2.Zero;
        foreach (var (reagent, amount) in brew.Made)
        {
            var skilled = IsSkilled(source, brew.Mixer, reagent);
            steady &= skilled;
            lost += soln.Comp.Solution.RemoveReagent(reagent, amount * (skilled ? SkilledSpoiledShare : SpoiledShare), ignoreReagentData: true);
        }

        if (lost > FixedPoint2.Zero)
            soln.Comp.Solution.AddReagent(Spoiled, lost);

        _solutions.UpdateChemicals(soln);
        return steady;
    }

    /// <summary>The mix bursts: 1d4 to everyone within 5 feet of it.</summary>
    private void Mishap(EntityUid source)
    {
        if (TerminatingOrDeleted(source))
            return;

        _popup.PopupCoordinates(Loc.GetString("cf-brew-mishap"), Transform(source).Coordinates, PopupType.MediumCaution);
        var near = new HashSet<Entity<MobStateComponent>>();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(source), MishapRange, near);
        var amount = _random.Next(1, MishapDie + 1);
        foreach (var creature in near)
        {
            if (!_mobState.IsDead(creature, creature.Comp))
                _effects.DealDamage(creature, creature, amount, MishapDamage, critical: false, area: true);
        }
    }
}

/// <inheritdoc cref="EntityEffectSystem{T, TEffect}"/>
public sealed partial class CFBrewedEffectSystem : EntityEffectSystem<SolutionComponent, CFBrewed>
{
    [Dependency] private CFBrewSystem _brews = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    protected override void Effect(Entity<SolutionComponent> entity, ref EntityEffectEvent<CFBrewed> args)
    {
        foreach (var (reagent, amount) in _prototypes.Index(args.Effect.Reaction).Products)
        {
            _brews.NoteBrewed(entity, reagent, amount * args.Scale);
        }
    }
}
