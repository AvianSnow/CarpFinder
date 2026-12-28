using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Items;
using Content.Shared.CF.Modular;
using Content.Shared.CF.Traits;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CF.Crafting;

/// <summary>
/// Learning formulas and the Craft activity at a workbench. A craft takes the recipe's few seconds,
/// then one Crafting check decides what happens to the materials on the bench.
/// Based on CP14's <c>CP14WorkbenchSystem</c>.
/// </summary>
public sealed partial class CFWorkbenchSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFCraftingSystem _crafting = default!;
    [Dependency] private CFRuneSystem _runes = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFModularSystem _modular = default!;

    private static readonly ProtoId<CFFeatPrototype> AlchemicalCrafting = "CFAlchemicalCrafting";
    private static readonly ProtoId<CFFeatPrototype> MagicalCrafting = "CFMagicalCrafting";
    private static readonly ProtoId<CFTraitPrototype> AlchemicalTrait = "Alchemical";
    private static readonly ProtoId<CFTraitPrototype> MagicalTrait = "Magical";

    [SubscribeLocalEvent]
    private void OnFormulaUsed(Entity<CFFormulaComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var learned = Learn(ent, args.User);
        _popup.PopupEntity(
            Loc.GetString(learned > 0 ? "cf-craft-learned" : "cf-craft-learned-nothing", ("count", learned)),
            args.User,
            args.User);
    }

    /// <summary>Adds what the formula teaches to the user's book and returns how many recipes were new.</summary>
    public int Learn(Entity<CFFormulaComponent> formula, EntityUid user)
    {
        var book = EnsureComp<CFFormulaBookComponent>(user);
        var learned = 0;

        foreach (var recipe in formula.Comp.Recipes)
        {
            if (book.Known.Add(recipe))
                learned++;
        }

        if (formula.Comp.Categories.Count > 0)
        {
            foreach (var recipe in _prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>())
            {
                if (!formula.Comp.Categories.Contains(recipe.Category))
                    continue;

                var (level, rarity) = ItemStats(recipe);
                if (level <= formula.Comp.MaxLevel && rarity == CFRarity.Common && book.Known.Add(recipe.ID))
                    learned++;
            }
        }

        Dirty(user, book);
        return learned;
    }

    private (int Level, CFRarity Rarity) ItemStats(CFCraftingRecipePrototype recipe)
    {
        return _prototypes.Index(recipe.Result).TryComp(out CFItemComponent? item, Factory)
            ? (item.Level, item.Rarity)
            : (0, CFRarity.Common);
    }

    public int Dc(CFCraftingRecipePrototype recipe)
    {
        var (level, rarity) = ItemStats(recipe);
        return CFCraftingRules.Dc(level, rarity);
    }

    /// <summary>The locale id of why <paramref name="user"/> cannot attempt the recipe, or null if they can.</summary>
    public string? BlockedReason(EntityUid user, CFCraftingRecipePrototype recipe)
    {
        if (recipe.AttachRune && !_runes.CanUseRecipe(user, recipe.Result))
            return "cf-rune-unknown";

        var rank = _crafting.Rank(user);
        if (rank < CFProficiencyRank.Trained)
            return "cf-craft-blocked-untrained";

        var (level, _) = ItemStats(recipe);
        var userLevel = CompOrNull<CFCombatantComponent>(user)?.Level ?? 0;
        if (level > userLevel)
            return "cf-craft-blocked-level";

        if (rank < CFCraftingRules.RequiredRank(level))
            return "cf-craft-blocked-rank";

        // Alchemical items and magic items each need their crafting feat (Alchemical Crafting, Magical Crafting).
        if (recipe.Category == CFRecipeCategory.Alchemy
            && _prototypes.Index(recipe.Result).TryComp(out CFTraitComponent? traits, Factory))
        {
            if (traits.HasTrait(AlchemicalTrait) && !_features.HasFeat(user, AlchemicalCrafting))
                return "cf-craft-blocked-alchemical";

            if (traits.HasTrait(MagicalTrait) && !_features.HasFeat(user, MagicalCrafting))
                return "cf-craft-blocked-magical";
        }

        return null;
    }

    public bool Knows(EntityUid user, CFCraftingRecipePrototype recipe)
    {
        return TryComp(user, out CFFormulaBookComponent? book) && book.Known.Contains(recipe.ID);
    }

    private static bool Offers(CFWorkbenchComponent bench, CFCraftingRecipePrototype recipe)
    {
        return bench.RecipeTags.Contains(recipe.Tag);
    }

    /// <summary>A copy, because using materials up changes the placer's own set.</summary>
    private HashSet<EntityUid> Placed(EntityUid bench)
    {
        var placed = new HashSet<EntityUid>();
        if (TryComp(bench, out ItemPlacerComponent? placer))
        {
            foreach (var item in placer.PlacedEntities)
            {
                // Something deleted on the bench can stay in the placer's set until its contact ends.
                if (!TerminatingOrDeleted(item))
                    placed.Add(item);
            }
        }

        return placed;
    }

    /// <summary>What lies on the bench, for the window's bar.</summary>
    public List<NetEntity> OnBench(EntityUid bench)
    {
        var items = new List<NetEntity>();
        foreach (var item in Placed(bench))
        {
            items.Add(GetNetEntity(item));
        }

        return items;
    }

    /// <summary>Whether each of the recipe's requirements is on the bench, in order.</summary>
    private List<bool> Met(CFCraftingRecipePrototype recipe, HashSet<EntityUid> placed)
    {
        var met = new List<bool>();
        foreach (var requirement in recipe.Requirements)
        {
            met.Add(requirement.IsMet(EntityManager, placed));
        }

        return met;
    }

    private bool HasMaterials(CFCraftingRecipePrototype recipe, HashSet<EntityUid> placed)
    {
        foreach (var requirement in recipe.Requirements)
        {
            if (!requirement.IsMet(EntityManager, placed))
                return false;
        }

        return true;
    }

    private bool HasProjectMaterials(CFCraftingRecipePrototype recipe, HashSet<EntityUid> placed)
    {
        if (recipe.DailySaving() is not { } saving)
            return false;
        for (var i = 0; i < recipe.Requirements.Count; i++)
        {
            var required = i == saving.Index ? saving.Reduced : recipe.Requirements[i];
            if (!required.IsMet(EntityManager, placed))
                return false;
        }
        return true;
    }

    private bool CanStart(Entity<CFWorkbenchComponent> bench, EntityUid user, CFCraftingRecipePrototype recipe,
        bool dailyProject)
    {
        if (!Offers(bench.Comp, recipe) || !Knows(user, recipe) || BlockedReason(user, recipe) != null)
            return false;

        if (!dailyProject)
            return HasMaterials(recipe, Placed(bench));
        return CompOrNull<CFSkillActionsComponent>(user)?.Worked != true
            && EntityManager.System<Content.Shared.Mobs.Systems.MobStateSystem>().IsAlive(user)
            && !EntityManager.System<CFFightSystem>().IsFighting(user)
            && HasProjectMaterials(recipe, Placed(bench));
    }

    [SubscribeLocalEvent]
    private void OnBeforeUiOpen(Entity<CFWorkbenchComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        SendState(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnItemPlaced(Entity<CFWorkbenchComponent> ent, ref ItemPlacedEvent args)
    {
        RefreshOpenUis(ent);
    }

    [SubscribeLocalEvent]
    private void OnItemRemoved(Entity<CFWorkbenchComponent> ent, ref ItemRemovedEvent args)
    {
        RefreshOpenUis(ent);
    }

    private void RefreshOpenUis(Entity<CFWorkbenchComponent> ent)
    {
        foreach (var actor in _ui.GetActors(ent.Owner, CFWorkbenchUiKey.Key))
        {
            SendState(ent, actor);
            return; // The UI is single-user, and the state belongs to that user.
        }
    }

    private void SendState(Entity<CFWorkbenchComponent> ent, EntityUid user)
    {
        _ui.SetUiState(ent.Owner, CFWorkbenchUiKey.Key, new CFWorkbenchState(Entries(ent, user), Modular(ent), OnBench(ent), Gear(ent, user)));
    }

    /// <summary>The window's list: only recipes this bench makes and this user has learned.</summary>
    public List<CFWorkbenchEntry> Entries(Entity<CFWorkbenchComponent> ent, EntityUid user)
    {
        var entries = new List<CFWorkbenchEntry>();
        var placed = Placed(ent);

        foreach (var recipe in _prototypes.EnumeratePrototypes<CFCraftingRecipePrototype>())
        {
            if (Offers(ent.Comp, recipe) && Knows(user, recipe))
                entries.Add(new CFWorkbenchEntry(recipe.ID, Dc(recipe), HasMaterials(recipe, placed), BlockedReason(user, recipe),
                    Met(recipe, placed), HasProjectMaterials(recipe, placed)));
        }

        return entries;
    }

    /// <summary>The items on the bench whose pieces this bench can change.</summary>
    public List<CFWorkbenchModularEntry> Modular(Entity<CFWorkbenchComponent> ent)
    {
        var entries = new List<CFWorkbenchModularEntry>();
        foreach (var item in Placed(ent))
        {
            if (TryComp(item, out CFModularComponent? modular) && ent.Comp.RecipeTags.Contains(modular.Bench))
            {
                entries.Add(new CFWorkbenchModularEntry(
                    GetNetEntity(item),
                    modular.Group,
                    new List<ProtoId<CFModularSlotPrototype>>(modular.Slots),
                    new Dictionary<ProtoId<CFModularSlotPrototype>, ProtoId<CFModularPartPrototype>>(modular.Installed)));
            }
        }

        return entries;
    }

    [SubscribeLocalEvent]
    private void OnModularMessage(Entity<CFWorkbenchComponent> ent, ref CFWorkbenchModularMessage args)
    {
        if (!TryGetEntity(args.Item, out var item)
            || !Placed(ent).Contains(item.Value)
            || !TryComp(item, out CFModularComponent? modular)
            || !ent.Comp.RecipeTags.Contains(modular.Bench))
            return;

        if (_modular.TrySet((item.Value, modular), args.Slot, args.Part))
            RefreshOpenUis(ent);
    }

    [SubscribeLocalEvent]
    private void OnCraftMessage(Entity<CFWorkbenchComponent> ent, ref CFWorkbenchCraftMessage args)
    {
        if (!_prototypes.TryIndex(args.Recipe, out var recipe) || !CanStart(ent, args.Actor, recipe, args.DailyProject))
            return;

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(
            EntityManager,
            args.Actor,
            args.DailyProject ? recipe.CraftTime + TimeSpan.FromSeconds(CFCraftingRecipePrototype.ExtraWorkSeconds) : recipe.CraftTime,
            new CFCraftDoAfterEvent { Recipe = recipe.ID, DailyProject = args.DailyProject },
            ent,
            ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });

        if (started)
            _audio.PlayPvs(ent.Comp.CraftSound, ent);
    }

    [SubscribeLocalEvent]
    private void OnCraftFinished(Entity<CFWorkbenchComponent> ent, ref CFCraftDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_prototypes.TryIndex(args.Recipe, out var recipe))
            return;

        args.Handled = true;
        TryCraft(ent, args.User, recipe, args.DailyProject);
        SendState(ent, args.User);
    }

    /// <summary>
    /// The Crafting check. Any success makes the item and uses the materials. A failure leaves them all on the bench.
    /// A critical failure ruins a tenth of them. Returns the degree, or null if the craft could not be attempted.
    /// </summary>
    public CFDegree? TryCraft(Entity<CFWorkbenchComponent> bench, EntityUid user, CFCraftingRecipePrototype recipe,
        bool dailyProject = false)
    {
        if (!CanStart(bench, user, recipe, dailyProject))
        {
            _popup.PopupEntity(Loc.GetString("cf-craft-cannot"), bench, user);
            return null;
        }

        var saving = dailyProject ? recipe.DailySaving() : null;
        if (saving != null)
        {
            // Reserve the one daily job only after the timer and the second check of all ingredients.
            var work = EnsureComp<CFSkillActionsComponent>(user);
            work.Worked = true;
            Dirty(user, work);
        }

        var dc = Dc(recipe);
        var degree = _conditions.RollSkillAgainst(user, CFCraftingRules.Skill, CFAbility.Intelligence, dc, out var total,
            itemBonus: SpecialtyBonus(user, recipe));
        var success = degree.IsSuccess();
        _popup.PopupEntity(
            Loc.GetString(
                success ? "cf-craft-roll-success" : "cf-craft-roll-failure",
                ("name", Identity.Entity(user, EntityManager)),
                ("total", total),
                ("dc", dc)),
            user,
            success ? PopupType.Medium : PopupType.MediumCaution);

        var placed = Placed(bench);
        if (success)
        {
            // Found first, because using the materials up changes what is on the bench.
            var runeTarget = recipe.AttachRune ? _runes.FindTarget(placed, recipe.Result) : null;
            for (var i = 0; i < recipe.Requirements.Count; i++)
            {
                var requirement = saving is { } deal && i == deal.Index ? deal.Reduced : recipe.Requirements[i];
                requirement.Consume(EntityManager, placed, requirement.Count);
            }

            if (!recipe.AttachRune)
                SpawnResults(bench, recipe);
            else if (runeTarget is { } target)
                _runes.Attach(target, recipe.Result, user);
        }
        else if (degree == CFDegree.CriticalFailure)
        {
            Ruin(recipe, placed);
            _popup.PopupEntity(Loc.GetString("cf-craft-ruined"), bench, user, PopupType.MediumCaution);
        }

        return degree;
    }

    /// <summary>What Specialty Crafting adds to this craft, past any better circumstance bonus the crafter has.</summary>
    public int SpecialtyBonus(EntityUid user, CFCraftingRecipePrototype recipe)
    {
        if (CompOrNull<CFSkillFeatsComponent>(user)?.Specialty is not { } specialty || !TryComp(user, out CFCombatantComponent? combat))
            return 0;

        var bonus = CFCraftSpecialties.Bonus(specialty, recipe, CFDefense.SkillRank(_prototypes, combat, CFCraftingRules.Skill));
        return _conditions.SkillBonus(user, CFCraftingRules.Skill, circumstanceFloor: bonus)
               - _conditions.SkillBonus(user, CFCraftingRules.Skill);
    }

    private void Ruin(CFCraftingRecipePrototype recipe, HashSet<EntityUid> placed)
    {
        var total = 0;
        foreach (var requirement in recipe.Requirements)
        {
            total += requirement.Count;
        }

        var ruined = CFCraftingRules.RuinedUnits(total);
        foreach (var requirement in recipe.Requirements)
        {
            if (ruined <= 0)
                return;

            var units = Math.Min(ruined, requirement.Count);
            requirement.Consume(EntityManager, placed, units);
            ruined -= units;
        }
    }

    private void SpawnResults(EntityUid bench, CFCraftingRecipePrototype recipe)
    {
        var coordinates = Transform(bench).Coordinates;
        for (var i = 0; i < recipe.ResultCount; i++)
        {
            var result = Spawn(recipe.Result, _transform.ToMapCoordinates(coordinates));
            _transform.SetCoordinates(
                result,
                coordinates.Offset(new Vector2(_random.NextFloat(-0.25f, 0.25f), _random.NextFloat(-0.25f, 0.25f))));
        }
    }
}
