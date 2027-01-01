using Content.Shared.CF.Classes;
using System.Linq;
using Content.Shared.CF.Languages;
using Content.Server.CF.GOAP.Influence;
using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Content.Shared.CF.Scent;
using Content.Shared.CF.Terrain;
using Robust.Shared.GameObjects;
using Content.Server.CF.Companions;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Character;

/// <summary>
/// Applies Carpfinder build data from the character profile when a player spawns.
/// </summary>
public sealed partial class CFCharacterSpawnSystem : EntitySystem
{
    /// <summary>The HUD deck's Common tab. Everyone has these.</summary>
    private static readonly EntProtoId[] BasicActions =
    {
        "CFActManeuver",
        "CFActGrapple",
        "CFActTumble",
        "CFActDemoralize",
        "CFActFeint",
        "CFActAid",
        "CFActRecall",
        "CFActHide",
        "CFActTakeCover",
        "CFActBalance",
        "CFActSeek",
    };

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<Entity<Content.Shared.Item.ItemComponent>> _dropped = new();
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFPartySystem _party = default!;
    [Dependency] private CFActionPoolSystem _actionPool = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFCompanionCallSystem _calls = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFInventorSystem _inventor = default!;
    [Dependency] private Content.Shared.CF.Spells.CFSpellbookSystem _spellbooks = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private Content.Server.CF.Shop.CFShopSystem _shop = default!;
    [Dependency] private Content.Server.CF.Shop.CFCoinSystem _coins = default!;

    /// <summary>Every character starts with their leftover coin in this, in a pocket.</summary>
    private const string WalletPrototype = "CFWallet";

    /// <summary>Carpfinder Speed of 25 feet is the usual human walk.</summary>
    private const float BaselineSpeedFeet = 25f;

    [SubscribeLocalEvent]
    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        ApplyBuild(args.Mob, args.Profile);
        GrantPurse(args.Mob, args.Profile, args.JobId);
        _factions.AssignJob(args.Mob, args.JobId);
        EnsureComp<CFPlayerCharacterComponent>(args.Mob);
        EnsureComp<CFHeroPointsComponent>(args.Mob);

        // Both come from the job's special, which runs before this event.
        if (TryComp(args.Mob, out CFJoinsPartyComponent? joins))
            _party.Join(args.Mob, joins.Party);

        // XP without the levels: the player takes each on the Level Up tab, so no pick is skipped.
        if (TryComp(args.Mob, out CFStartingXpComponent? starting) && TryComp(args.Mob, out CFExperienceComponent? xp))
        {
            xp.Xp += Math.Max(0, starting.Xp);
            Dirty(args.Mob, xp);
        }

        SpawnCompanion(args.Mob, args.Profile);
    }

    /// <summary>
    /// Brings the pet picked in the lobby into the game beside the character. Chosen pet gear is placed on the same tile.
    /// Role loadout items are equipped by the station spawner. With none picked, the owner picks from the Call companion
    /// button (<see cref="CFCompanionCallSystem"/>), unless there is only one it could be, as with a construct.
    /// </summary>
    private void SpawnCompanion(EntityUid mob, Content.Shared.Preferences.HumanoidCharacterProfile profile)
    {
        var build = profile.CFBuild;
        var pet = PickPet(mob, build, 0, null);
        if (pet != null && (pet.ID == build.PetId || CFPetMath.Options(_prototypes, build, pet.Kind, _sizes.Size(mob)).Count == 1))
            SpawnPet(mob, build, pet, CFAttributeMath.Snapshot(_prototypes, profile), 0, build.PetName, newGear: true);

        _calls.Refresh(mob);
    }

    /// <summary>
    /// The build's pet appears if none of that kind is alive, the picked one or else the first there is. Pass
    /// <paramref name="kind"/> for that kind alone. Its AC is set from its master by <c>CFCompanionSystem.MatchOwnerLevel</c>.
    /// </summary>
    public void EnsureCompanion(EntityUid mob, CFCharacterBuildData build, int level, CFPetKind? kind = null)
    {
        if (PickPet(mob, build, level, kind) is not { } pet || _calls.Body(mob, pet.Kind) is { } body && !_mobState.IsDead(body))
            return;

        SpawnPet(mob, build, pet, null, level, build.PetName, newGear: true);
    }

    private CFPetPrototype? PickPet(EntityUid mob, CFCharacterBuildData build, int level, CFPetKind? only)
    {
        var rider = _sizes.Size(mob);
        var steed = only is null or CFPetKind.Companion && CFPetMath.GrantsSteed(_prototypes, build, level);
        if (!string.IsNullOrEmpty(build.PetId)
            && _prototypes.TryIndex<CFPetPrototype>(build.PetId, out var saved)
            && (only == null || saved.Kind == only)
            && (!steed || CFPetMath.IsSteed(saved, rider, build))
            && CFPetMath.BuildGrants(_prototypes, build, saved.Kind, level))
        {
            return saved;
        }

        if (steed)
        {
            return _prototypes.TryIndex<CFPetPrototype>(CFPetMath.DefaultSteed, out var horse) && CFPetMath.IsSteed(horse, rider, build)
                ? horse
                : null;
        }

        foreach (var kind in PetKinds)
        {
            if (only != null && kind != only)
                continue;

            if (CFPetMath.Options(_prototypes, build, kind, rider, level) is { Count: > 0 } options)
                return options[0];
        }

        return null;
    }

    private static readonly CFPetKind[] PetKinds = { CFPetKind.Companion, CFPetKind.Familiar, CFPetKind.Construct };

    /// <summary>
    /// Makes the pet's body on floor beside its master, with the statistics of the master's level. <paramref name="newGear"/>
    /// gives it the gear picked in the lobby: only for the first body, or each one called back would bring a free set.
    /// </summary>
    public EntityUid SpawnPet(EntityUid mob, CFCharacterBuildData build, CFPetPrototype pet, CFCharacterSheet? sheet, int level, string name, bool newGear)
    {
        var steed = CFPetMath.GrantsSteed(_prototypes, build, level);
        var spot = _calls.FindSpot(mob) ?? Transform(mob).Coordinates;
        var prototype = _prototypes.HasIndex<EntityPrototype>(pet.Entity) ? pet.Entity : "CFSummon";
        var companion = SpawnAttachedTo(prototype, spot);
        _companions.Bind(mob, companion);
        if (TryComp(companion, out CFCompanionComponent? bound))
            bound.PetId = pet.ID;
        _features.GrantPetSenses(companion, pet.Senses);

        NamePet(companion, name);

        // An animal companion is an animal, which Heal Animal asks for. The bodies are stock ones with no traits.
        if (pet.Kind == CFPetKind.Companion)
        {
            var traits = EnsureComp<Content.Shared.CF.Traits.CFTraitComponent>(companion);
            traits.Traits.Add("Animal");
            if (steed && TryComp(mob, out Content.Shared.CF.Traits.CFTraitComponent? champion))
            {
                if (champion.HasTrait("Holy"))
                    traits.Traits.Add("Holy");
                if (champion.HasTrait("Unholy"))
                    traits.Traits.Add("Unholy");
            }
            Dirty(companion, traits);
        }

        // The worn item applies the same AC and Speed adjustments as the builder preview.
        var block = CFPetMath.Present(pet, build, sheet, includeBarding: false);
        var combat = EnsureComp<CFCombatantComponent>(companion);
        combat.Level = block.Level;
        if (pet.Kind == CFPetKind.Companion)
            _companions.ApplyAnimalStats(companion, combat, block, build);
        else
            _sizes.SetSize(companion, combat, pet.BodySize, scaleSprite: pet.BodySize == CFSize.Large);
        combat.ArmorClass = block.ArmorClass;
        combat.MaxHp = block.HitPoints;
        combat.CurrentHp = block.HitPoints;
        if (pet.Kind == CFPetKind.Companion && pet.Speeds.Find(speed => speed.Name == "Speed") is { } land)
        {
            combat.SpeedFeet = land.Feet;
            var scale = combat.SpeedFeet / BaselineSpeedFeet;
            _speed.ChangeBaseSpeed(companion, 2.5f * scale, 4.5f * scale, 20f);
        }

        if (pet.Speeds.Find(speed => speed.Name == "swim") is { } swim)
        {
            var walker = EnsureComp<CFTerrainWalkerComponent>(companion);
            walker.SwimFeet = swim.Feet;
            Dirty(companion, walker);
        }
        Dirty(companion, combat);

        // A construct innovation takes its Inventor's modifications.
        if (pet.Kind == CFPetKind.Construct)
            _inventor.ApplyConstructModifications(mob, companion);

        if (newGear && pet.Kind == CFPetKind.Companion && build.PetBarding is "light" or "heavy")
        {
            var id = build.PetBarding == "heavy" ? "CFHeavyBarding" : "CFLightBarding";
            var item = SpawnAttachedTo(id, Transform(companion).Coordinates);
            if (!WearPetGear(companion, item))
                _transform.SetCoordinates(item, Transform(mob).Coordinates);
        }

        _companions.ComeAlong(companion);
        if (!newGear)
            return companion;

        foreach (var gearId in build.PetGear)
        {
            if (!_prototypes.TryIndex<CFPetGearPrototype>(gearId, out var gear))
                continue;
            if (!_prototypes.HasIndex<EntityPrototype>(gear.Entity))
                continue;

            var item = SpawnAttachedTo(gear.Entity, Transform(companion).Coordinates);
            if (!WearPetGear(companion, item))
                _transform.SetCoordinates(item, Transform(mob).Coordinates);
        }

        return companion;
    }

    /// <summary>A pet with a name loses the number stock puts after an animal's. With none, it stays as it is.</summary>
    public void NamePet(EntityUid pet, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        RemComp<Content.Shared.NameIdentifier.NameIdentifierComponent>(pet);
        _meta.SetEntityName(pet, name.Trim());
    }

    /// <summary>
    /// Puts a piece of pet gear on the pet, in the first of its slots that takes it: the collar on the neck, the
    /// saddlebags on the back, barding on the body. What it cannot wear stays at its master's feet.
    /// </summary>
    public bool WearPetGear(EntityUid pet, EntityUid item)
    {
        if (!_inventory.TryGetSlots(pet, out var slots))
            return false;

        foreach (var slot in slots)
        {
            if (_inventory.TryEquip(pet, item, slot.Name, silent: true))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Stock puts a bought item in a hand and leaves it at the character's feet when both are full, which is where a third
    /// weapon or a pouch of rounds ended up. By now the clothes and backpack are on, so what lies there is worn (belt,
    /// neck, suit storage, pockets) or goes into the bag, and only what fits nowhere is left on the ground.
    /// </summary>
    private void PickUpBought(EntityUid mob)
    {
        _dropped.Clear();
        _lookup.GetEntitiesInRange(Transform(mob).Coordinates, 0.2f, _dropped, LookupFlags.Uncontained | LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var item in _dropped)
        {
            // Only what this spawn made: someone else's dropped sword on the arrival tile stays theirs.
            if (HasComp<CFItemPriceComponent>(item)
                && MetaData(item).CreationTick == MetaData(mob).CreationTick
                && Transform(item).ParentUid == Transform(mob).ParentUid)
                _shop.Give(mob, item, wear: true);
        }
    }

    private const int BargainHunterCopper = 200;

    private void GrantPurse(EntityUid mob, Content.Shared.Preferences.HumanoidCharacterProfile profile, string? jobId)
    {
        PickUpBought(mob);
        var copies = CFCoins.AffordableCopies(profile, _prototypes, out var left);
        foreach (var (item, count) in copies)
        {
            for (var i = 0; i < count; i++)
            {
                _shop.GiveOne(mob, item, wear: true);
            }
        }

        _shop.HoldShield(mob);
        // Bargain Hunter, when it was had from the start.
        if (CompOrNull<CFCombatOptionsComponent>(mob)?.BargainHunter == true)
            left += BargainHunterCopper;

        GiveWallet(mob, left);
    }

    /// <summary>
    /// Gives the character a wallet holding <paramref name="copper"/> in coins: in a pocket, else a hand or the bag.
    /// </summary>
    public EntityUid GiveWallet(EntityUid mob, int copper)
    {
        var wallet = SpawnAttachedTo(WalletPrototype, Transform(mob).Coordinates);
        if (!_inventory.TryEquip(mob, wallet, "pocket1", silent: true, force: true)
            && !_inventory.TryEquip(mob, wallet, "pocket2", silent: true, force: true))
            _shop.Give(mob, wallet);

        _coins.PayInto(wallet, mob, copper);
        return wallet;
    }

    public void ApplyBuild(EntityUid mob, Content.Shared.Preferences.HumanoidCharacterProfile profile)
    {
        var sheet = CFAttributeMath.Snapshot(_prototypes, profile);

        var ancestryId = sheet.Ancestry?.ID;
        var classId = sheet.Class?.ID;
        // The build comes from a client, so a feat it cannot have goes before anything reads it.
        var checkedBuild = profile.CFBuild.Clone();
        // These slots are earned in play. A lobby profile cannot grant them in advance.
        checkedBuild.LaterPicks.Clear();
        checkedBuild.AbilityBoostsLevel10.Clear();
        checkedBuild.PartialBoosts.Clear();
        for (var level = 6; level <= CFExperienceComponent.MaxLevel; level++)
        {
            checkedBuild.BonusSkillIncreases.Remove(level);
            checkedBuild.BonusSkillFeats.Remove(level);
        }
        // Saved builds can still include the first five levels. Check the slot before a
        // future pick can grant training, qualify a dependent feat or reach the XP record.
        CheckEarlyFeats(checkedBuild, ancestryId);
        CFSkills.DropUnqualifiedFeats(_prototypes, checkedBuild, ancestryId);
        var chosenFeats = CFSkills.SelectedFeats(_prototypes, checkedBuild, ancestryId, classId, 1);
        CFHeritagePrototype? heritage = null;
        if (profile.CFBuild.Heritage != null)
            _prototypes.TryIndex(profile.CFBuild.Heritage.Value, out heritage);
        if (heritage != null && !heritage.Fits(sheet.Ancestry?.ID))
            heritage = null;
        EntityManager.System<CFKitsuneSystem>().BeforeRebuild(mob, ancestryId, heritage?.ID, chosenFeats);

        var abilities = EnsureComp<CFAbilityScoreComponent>(mob);
        abilities.AbilityModifiers = new Dictionary<CFAbility, int>(sheet.Modifiers);
        Dirty(mob, abilities);

        var combatant = EnsureComp<CFCombatantComponent>(mob);
        combatant.Level = 1;
        _sizes.SetSize(mob, combatant, CFBodySize.SizeOf(_prototypes, profile.Species, profile.CFBuild));
        combatant.ArmorFromEquipment = true;
        combatant.MaxHp = sheet.MaxHp;
        combatant.CurrentHp = sheet.MaxHp;
        combatant.ClassId = profile.CFBuild.Class?.Id;
        combatant.BackgroundId = profile.CFBuild.Background?.Id;
        combatant.KeyAbility = sheet.Class == null ? null : CFClassChoices.KeyAbility(_prototypes, profile.CFBuild, sheet.Class);
        _armor.RefreshArmorClass(mob);

        // The build comes from a client, so its size is kept within the PF2e size here.
        var (height, width) = CFBodySize.Of(_prototypes, profile.Species, profile.CFBuild);
        var bodySize = EnsureComp<CFBodySizeComponent>(mob);
        bodySize.Height = height;
        bodySize.Width = width;
        Dirty(mob, bodySize);

        var speedBonus = 0;
        combatant.TrainedSkills = CFSkills.CollectTrainedSkills(_prototypes, checkedBuild, ancestryId, classId, 1);
        combatant.SkillIncreases.Clear();
        var xp = EnsureComp<CFExperienceComponent>(mob);
        xp.Xp = 0;
        _features.SetDailyFeat(mob, xp, null);
        xp.DailyPlan.RemoveAll(pick => pick.Source == "class:Fighter:Combat Flexibility");
        CopyLevelPicks(mob, xp, checkedBuild, ancestryId, sheet.Modifiers);
        // The same feat may have a different weapon after editing the character.
        combatant.UnconventionalWeapon = null;
        if (chosenFeats.Any(feat => feat.ID == "CFUnconventionalWeaponry"))
            _features.ApplyOptionPicks(mob, "CFUnconventionalWeaponry");
        combatant.LoreNames.Clear();
        foreach (var chosen in chosenFeats)
        {
            speedBonus += Math.Max(0, chosen.SpeedBonus);
            foreach (var lore in chosen.Lores)
            {
                if (!combatant.LoreNames.Contains(lore))
                    combatant.LoreNames.Add(lore);
            }
        }
        combatant.TemporaryHp = 0;
        combatant.Dying = 0;
        combatant.Wounded = 0;
        Dirty(mob, combatant);
        _features.ReconcileBuild(mob, ancestryId, heritage?.ID, classId, chosenFeats,
            CFAttributeMath.HasDarkvision(sheet.Ancestry, heritage), CFClassChoices.Selected(_prototypes, checkedBuild));
        ApplyAncestry(mob, sheet.Ancestry, heritage, speedBonus);
        var languages = EnsureComp<CFLanguagesComponent>(mob);
        languages.Known = CFLanguageRules.Known(_prototypes, sheet.Ancestry, profile.CFBuild.Languages, sheet.Modifiers);
        // A rebuild resets Known, but already granted feats do not run again. Restore only
        // validated choices that are available now, never a language planned for a later level.
        if (xp.OptionPicks.Count > 0)
        {
            foreach (var slot in CFOptionChoices.Slots(_prototypes, checkedBuild, ancestryId, 1))
            {
                if (slot.Choice.Kind != CFOptionChoiceKind.Language)
                    continue;

                var pick = xp.OptionPicks.FirstOrDefault(p => p.Source == slot.Source && p.Slot == slot.Slot);
                if (pick != null && !languages.Known.Contains(pick.Value))
                    languages.Known.Add(pick.Value);
            }
        }
        if (languages.Speaking is { } speaking && !languages.Known.Contains(speaking))
            languages.Speaking = null;
        Dirty(mob, languages);
        _actionPool.Ensure(mob);
        ApplySpellbook(mob, profile, sheet.Class);
        GrantSpellActions(mob, profile, sheet.Class);
        ApplyFeatures(mob, profile, sheet.Ancestry, heritage, sheet.Class, chosenFeats);
    }

    /// <summary>
    /// Copies a build's picks for every level onto the character's XP record, each checked, because a build comes from a
    /// client. Spawning does this with the lobby's build, and taking a level does it again with that level's picks.
    /// </summary>
    public void CopyLevelPicks(
        EntityUid mob,
        CFExperienceComponent xp,
        CFCharacterBuildData checkedBuild,
        string? ancestryId,
        IReadOnlyDictionary<CFAbility, int> modifiers)
    {
        xp.Build = checkedBuild;
        xp.AncestryId = ancestryId;
        xp.AncestryFeat = IdOf(checkedBuild.AncestryFeat);
        xp.ClassFeat = IdOf(checkedBuild.ClassFeat);
        xp.ClassFeatLevel2 = IdOf(checkedBuild.ClassFeatLevel2);
        xp.ClassFeatLevel4 = IdOf(checkedBuild.ClassFeatLevel4);
        xp.AncestryFeatLevel5 = IdOf(checkedBuild.AncestryFeatLevel5);
        xp.ArchetypeFeatLevel2 = ArchetypeFeat(checkedBuild, ancestryId, 2);
        xp.ArchetypeFeatLevel4 = ArchetypeFeat(checkedBuild, ancestryId, 4);
        xp.SkillFeatLevel2 = QualifiedFeat(checkedBuild, ancestryId, checkedBuild.SkillFeatLevel2, 2, skillSlot: true);
        xp.GeneralFeatLevel3 = QualifiedFeat(checkedBuild, ancestryId, checkedBuild.GeneralFeatLevel3, 3, skillSlot: false);
        xp.SkillFeatLevel4 = QualifiedFeat(checkedBuild, ancestryId, checkedBuild.SkillFeatLevel4, 4, skillSlot: true);
        xp.SkillIncreaseLevel3 = KnownSkill(checkedBuild.SkillIncreaseLevel3);
        xp.SkillIncreaseLevel5 = KnownSkill(checkedBuild.SkillIncreaseLevel5);
        xp.BonusSkillFeats = checkedBuild.BonusSkillFeats
            .Where(pair => pair.Key > 1 && QualifiedFeat(checkedBuild, ancestryId, new ProtoId<CFFeatPrototype>(pair.Value), pair.Key, skillSlot: true) != null)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        xp.BonusSkillIncreases = checkedBuild.BonusSkillIncreases
            .Where(pair => _prototypes.HasIndex<CFAbilitySkillPrototype>(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        xp.AbilityBoostsLevel5 = checkedBuild.AbilityBoostsLevel5.Distinct().Take(CFAttributeMath.LevelFiveBoostCount).ToList();
        xp.ClassChoices = CFClassChoices.Selected(_prototypes, checkedBuild).Select(choice => choice.ID).ToList();
        xp.OptionPicks = CFOptionChoices.Valid(_prototypes, checkedBuild, ancestryId);
        // Only spells of the tradition the class casts from, and none for a class that does not cast.
        xp.SpellPicks = CFSpellSlots.Allowed(_prototypes, checkedBuild).Select(spell => spell.Copy()).ToList();

        CFAncestryPrototype? ancestry = null;
        if (ancestryId != null)
            _prototypes.TryIndex(ancestryId, out ancestry);

        xp.LanguageLevel5 = CFLanguageRules.LevelFiveLanguage(modifiers, xp.AbilityBoostsLevel5)
            ? CFLanguageRules.LevelFivePick(_prototypes, ancestry, checkedBuild.Languages, modifiers)?.Id
            : null;
        Dirty(mob, xp);
    }

    /// <summary>The archetype feat in a level's slot, if the variant is on, it fits the slot and the build qualifies for it.</summary>
    private string? ArchetypeFeat(CFCharacterBuildData build, string? ancestryId, int level)
    {
        if (!CFArchetypes.FreeArchetype()
            || CFArchetypes.Slot(build, level) is not { } id
            || !_prototypes.TryIndex(id, out CFFeatPrototype? feat)
            || !CFArchetypes.Fits(_prototypes, build, feat, level)
            || !CFSkills.MeetsPrerequisites(_prototypes, build, ancestryId, feat, level))
        {
            return null;
        }

        return feat.ID;
    }

    /// <summary>The feat, if it fits the slot and the build meets its skill requirement by that level.</summary>
    private string? QualifiedFeat(
        CFCharacterBuildData build,
        string? ancestryId,
        ProtoId<CFFeatPrototype>? id,
        int level,
        bool skillSlot)
    {
        if (id == null || !_prototypes.TryIndex(id.Value, out var feat))
            return null;

        var fits = skillSlot ? feat.FitsSkillSlot(level) : feat.FitsGeneralSlot(level);
        return fits && CFSkills.Qualifies(_prototypes, build, ancestryId, feat, level) ? feat.ID : null;
    }

    private string? KnownSkill(ProtoId<CFAbilitySkillPrototype>? skill)
    {
        return skill != null && _prototypes.HasIndex(skill.Value) ? skill.Value.Id : null;
    }

    private void ApplyAncestry(EntityUid mob, CFAncestryPrototype? ancestry, CFHeritagePrototype? heritage, int speedBonus)
    {
        var speed = CFAttributeMath.EffectiveSpeed(ancestry, heritage) + Math.Max(0, speedBonus);
        if (speed > 0 && TryComp(mob, out CFCombatantComponent? combat))
        {
            combat.SpeedFeet = speed;
            Dirty(mob, combat);
        }

        if (speed > 0)
        {
            var scale = speed / BaselineSpeedFeet;
            // 2.5 walk, 4.5 sprint, and 20 acceleration are the usual humanoid speeds.
            _speed.ChangeBaseSpeed(mob, 2.5f * scale, 4.5f * scale, 20f);
        }
    }

    /// <summary>
    /// Known spells become radial actions when a matching <c>CF{spell}</c> entity exists.
    /// </summary>
    private void GrantSpellActions(EntityUid mob, Content.Shared.Preferences.HumanoidCharacterProfile profile, CFClassPrototype? cls)
    {
        // A class that does not cast gets nothing from the spells tab: its spells come from grants.
        if (cls?.Spellcasting is not { } casting)
            return;

        // Picks for later levels wait for GrowSpellbook. A spell with no slot of its rank would otherwise be at will.
        var allowed = CFSpellSlots.Allowed(_prototypes, profile.CFBuild);
        foreach (var pick in CFSpellSlots.Within(allowed, casting.AllSlotsAt(1), _prototypes))
        {
            _features.GrantSpell(mob, pick.Spell, CFCastingEntries.ClassEntry(cls.ID));
        }
    }

    /// <summary>
    /// Gives a caster its new level's slots, and the spells picked for them in the lobby. A prepared caster has them ready at once,
    /// as well as planned for its next long rest.
    /// </summary>
    public void GrowSpellbook(EntityUid mob, CFClassPrototype cls, int level, CFExperienceComponent xp)
    {
        var entry = CFCastingEntries.ClassEntry(cls.ID);
        if (cls.Spellcasting is not { } casting
            || !TryComp(mob, out CFSpellbookComponent? comp)
            || CFCastingEntries.Find(comp, entry) is not { } book)
        {
            return;
        }

        var before = casting.AllSlotsAt(level - 1);
        var after = casting.AllSlotsAt(level);
        var known = CFSpellSlots.Within(xp.SpellPicks, before, _prototypes);
        foreach (var pick in CFSpellSlots.Within(xp.SpellPicks, after, _prototypes))
        {
            if (known.Exists(old => old.Rank == pick.Rank && old.Index == pick.Index))
                continue;

            _features.GrantSpell(mob, pick.Spell, entry);
            if (pick.Rank <= 0)
                continue;

            if (!casting.Prepared)
            {
                book.KnownAtRank.Add(new CFPreparedSlot(pick.Spell, pick.Rank));
                continue;
            }

            if (!book.Repertoire.Contains(pick.Spell))
                book.Repertoire.Add(pick.Spell);

            book.PreparedSlots.Add(new CFPreparedSlot(pick.Spell, pick.Rank));
            book.PlannedSlots.Add(new CFPreparedSlot(pick.Spell, pick.Rank));
        }

        // Divine Font's slots move up to the new highest rank, so Heal and Harm heighten with the cleric.
        book.Slots = new List<int>(after);
        _spellbooks.AddFontSlots(mob, book);

        book.PreparableSlots = new List<int>(after);
        while (book.Expended.Count < book.Slots.Count)
        {
            book.Expended.Add(0);
        }

        Dirty(mob, comp);
    }

    /// <summary>
    /// Copies class spell slots onto the mob so the HUD can draw pips.
    /// Expended slots come from the character sheet. Cantrips stay in index 0 and are not drawn.
    /// </summary>
    private void ApplySpellbook(EntityUid mob, Content.Shared.Preferences.HumanoidCharacterProfile profile, CFClassPrototype? cls)
    {
        var casting = cls?.Spellcasting;
        if (casting == null)
            return;

        // The class's entry is made first, so it is the main one. Entries from grants are added after it.
        var comp = EnsureComp<CFSpellbookComponent>(mob);
        comp.Entries.Clear();
        var book = new CFCastingEntry
        {
            Id = CFCastingEntries.ClassEntry(cls!.ID),
            Tradition = CFClassChoices.Tradition(_prototypes, profile.CFBuild, casting.Tradition),
            Ability = casting.Ability,
        };
        comp.Entries.Add(book);
        book.Slots.Add(casting.Cantrips);
        book.Slots.AddRange(casting.Slots);

        book.Expended.Clear();
        for (var i = 0; i < book.Slots.Count; i++)
            book.Expended.Add(0);

        foreach (var pick in CFSpellSlots.Allowed(_prototypes, profile.CFBuild))
        {
            if (!pick.Expended || !pick.HasSpell || pick.Rank < 0 || pick.Rank >= book.Expended.Count)
                continue;

            book.Expended[pick.Rank]++;
        }

        ApplyPrepared(book, profile, casting);

        // A character built a second time starts its class state over. Divine Font comes back with the Cleric's feature.
        RemComp<Content.Shared.CF.Spells.CFDivineFontComponent>(mob);
        Dirty(mob, comp);
    }

    /// <summary>A prepared caster starts with one charge per spell picked in the lobby, and plans the same for its next long rest.</summary>
    private void ApplyPrepared(
        CFCastingEntry book,
        Content.Shared.Preferences.HumanoidCharacterProfile profile,
        CFSpellcasting casting)
    {
        book.Prepared = casting.Prepared;
        book.PreparedSlots.Clear();
        book.PlannedSlots.Clear();
        book.Repertoire.Clear();
        book.SpareSlotSpells.Clear();
        book.KnownAtRank.Clear();
        book.SignatureSpells.Clear();
        book.PreparableSlots = new List<int>(book.Slots);
        foreach (var pick in CFSpellSlots.Within(CFSpellSlots.Allowed(_prototypes, profile.CFBuild), book.Slots, _prototypes))
        {
            if (pick.Rank <= 0)
                continue;

            if (!casting.Prepared)
            {
                book.KnownAtRank.Add(new CFPreparedSlot(pick.Spell, pick.Rank));
                continue;
            }

            if (!book.Repertoire.Contains(pick.Spell))
                book.Repertoire.Add(pick.Spell);

            book.PreparedSlots.Add(new CFPreparedSlot(pick.Spell, pick.Rank, pick.Expended));
            book.PlannedSlots.Add(new CFPreparedSlot(pick.Spell, pick.Rank));
        }
    }

    /// <summary>
    /// What every character has, then the grants of everything chosen for level 1.
    /// Later feats are stored on <see cref="CFExperienceComponent"/> and granted on level up.
    /// </summary>
    private void ApplyFeatures(
        EntityUid mob,
        Content.Shared.Preferences.HumanoidCharacterProfile profile,
        CFAncestryPrototype? ancestry,
        CFHeritagePrototype? heritage,
        CFClassPrototype? cls,
        List<CFFeatPrototype> feats)
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        EnsureComp<CFGOAPScentEmitterComponent>(mob);
        EnsureComp<CFScentComponent>(mob);
        _features.GrantAction(mob, "CFActLeap");
        foreach (var action in BasicActions)
            _features.GrantAction(mob, action);

        if (ancestry != null)
            _features.Apply(mob, ancestry.Grants, $"ancestry:{ancestry.ID}");

        if (heritage != null)
        {
            _features.Apply(mob, heritage.Grants, $"heritage:{heritage.ID}");
            _features.ApplyOptionPicks(mob, heritage.ID);
        }

        if (_prototypes.Resolve(profile.CFBuild.Background, out var background))
            _features.Apply(mob, background.Grants, $"background:{background.ID}");

        if (cls != null)
            _features.ApplyClassFeatures(mob, cls, 1);

        foreach (var choice in CFClassChoices.Selected(_prototypes, profile.CFBuild))
        {
            _features.ApplyClassChoice(mob, choice, 1);
            _features.ApplyOptionPicks(mob, choice.ID);
        }

        if (CFClassChoices.SelectedDeity(_prototypes, profile.CFBuild) is { } deity)
            _features.Apply(mob, deity.Grants, $"deity:{deity.ID}");

        foreach (var feat in feats)
            ApplyFeat(mob, feat, options, adjustSpeed: false);

        Dirty(mob, options);

        // A grant can raise an armor proficiency, so AC is worked out again now they have all run.
        _armor.RefreshArmorClass(mob);
    }

    /// <summary>Trains the feat's skills, replaces the fist when it should, and runs the feat's grants.</summary>
    public void ApplyFeat(EntityUid mob, CFFeatPrototype feat, CFCombatOptionsComponent? options = null, bool adjustSpeed = true)
    {
        _features.ApplyFeat(mob, feat, adjustSpeed);
    }

    /// <summary>Armor class follows the new level. Hit points are changed by the level-up itself.</summary>
    public void RefreshArmorClass(EntityUid mob)
    {
        _armor.RefreshArmorClass(mob);
    }

    internal void CheckEarlyFeats(CFCharacterBuildData build, string? ancestryId)
    {
        // Check the saved slots in order. A later pick must neither qualify an earlier
        // one nor cause it to be discarded as a duplicate.
        var ancestry = build.AncestryFeat;
        var first = build.ClassFeat;
        var second = build.ClassFeatLevel2;
        var fourth = build.ClassFeatLevel4;
        var fifth = build.AncestryFeatLevel5;
        build.AncestryFeat = null;
        build.ClassFeat = null;
        build.ClassFeatLevel2 = null;
        build.ClassFeatLevel4 = null;
        build.AncestryFeatLevel5 = null;

        ProtoId<CFFeatPrototype>? Checked(ProtoId<CFFeatPrototype>? pick, int level, bool ancestrySlot = false)
        {
            if (pick is not { } id || !_prototypes.TryIndex(id, out CFFeatPrototype? feat))
                return null;

            var fits = ancestrySlot
                ? feat.Fits(ancestryId, level)
                : feat.FitsClass(build.Class?.Id, level) && CFClassChoices.MeetsRequirement(_prototypes, build, feat);
            if (!fits || !CFSkills.Qualifies(_prototypes, build, ancestryId, feat, level)
                || CFSkills.SelectedFeats(_prototypes, build, ancestryId, build.Class?.Id, level)
                    .Any(existing => existing.ID == feat.ID))
                return null;

            return pick;
        }

        build.AncestryFeat = Checked(ancestry, 1, ancestrySlot: true);
        build.ClassFeat = Checked(first, 1);
        build.ClassFeatLevel2 = Checked(second, 2);
        build.ClassFeatLevel4 = Checked(fourth, 4);
        build.AncestryFeatLevel5 = Checked(fifth, 5, ancestrySlot: true);
    }

    private static string? IdOf(ProtoId<CFFeatPrototype>? feat)
    {
        return feat?.Id;
    }
}
