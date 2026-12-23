using Content.Shared.Actions;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Scent;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Traits;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Overlays;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>A stock overlay the character had before its first CF vision grant.</summary>
[RegisterComponent]
public sealed partial class CFVisionOverlayComponent : Component
{
    public (bool Enabled, bool Prioritized, Color Color, float Noise)? Original;
}

/// <summary>
/// Runs the <see cref="CFGrant"/> lists of a character's options, at spawn and on level-up.
/// Grants are the one way an option changes a character: add a <c>grants</c> entry, not a case in code.
/// </summary>
public sealed partial class CFCharacterFeatureSystem : EntitySystem
{
    /// <summary>How much low-light vision brightens the dark. Darkvision is about twice this.</summary>
    private static readonly Color LowLightColor = new((byte) 0x9B, (byte) 0xB6, (byte) 0xFF, (byte) 0x18);

    private static readonly Color DarkvisionColor = new((byte) 0x9B, (byte) 0xB6, (byte) 0xFF, (byte) 0x30);

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    /// <summary>The Speed that stock walking and running stand for, in feet.</summary>
    private const float BaselineSpeedFeet = 25f;

    /// <summary>
    /// Runs one option's grants. <paramref name="source"/> names the option, and a source that has run does nothing,
    /// so gaining the same option a second way does not double its bonuses or its gear.
    /// </summary>
    public void Apply(EntityUid mob, IReadOnlyList<CFGrant> grants, string source)
    {
        if (grants.Count == 0)
            return;

        var features = EnsureComp<CFCharacterFeaturesComponent>(mob);
        var args = new CFGrantArgs(mob, source);
        if (!features.Applied.Add(source))
        {
            // A rebuild clears the list of Lore specialties. Restore names without
            // handing out equipment or other one-time rewards again.
            foreach (var grant in grants)
            {
                if (grant is CFGrantLore)
                    grant.Apply(EntityManager, args);
            }
            return;
        }

        var returning = features.RetiredSources.Remove(source);
        foreach (var grant in grants)
        {
            // Only replay grants that ReconcileBuild can undo.
            if (returning && grant is not (CFGrantAction or CFGrantChosenAction or CFGrantLight or CFGrantSeek or CFGrantSpriteDream
                or CFGrantKitsune or CFGrantStarOrb or CFGrantUnarmedAttack or CFGrantImprovisation
                or CFGrantBalance { Cause: null } or CFGrantLore or CFGrantProficiency
                or CFGrantFeat { Feat.Id: "CFUntrainedImprovisation" or "CFQuickDisguise" } or CFGrantSpellcasting { Entry: "innate:Kitsune" }
                or CFGrantSense { Sense: CFSense.Darkvision or CFSense.LowLightVision })
                && !(grant is CFGrantOption { Option: { } option, PointMark: null } && SimpleOptions.ContainsKey(option)))
                continue;
            if (grant is CFGrantUnarmedAttack attack)
                TrackAttack(mob, source, attack);
            else
                TrackSenses(mob, source, grant);
            grant.Apply(EntityManager, args);
        }
    }

    /// <summary>
    /// Gives a feat: its skills, its natural attack if it beats the one the character has, its grants, and the picks made for
    /// it. A feat the character already has does nothing, so one granted by a heritage and also picked is not doubled.
    /// </summary>
    /// <param name="adjustSpeed">A Speed bonus is applied here on level-up. At spawn the build's Speed already counts it.</param>
    public void ApplyFeat(EntityUid mob, CFFeatPrototype feat, bool adjustSpeed = true)
    {
        if (!EnsureComp<CFCharacterFeaturesComponent>(mob).Applied.Add($"featTaken:{feat.ID}"))
            return;

        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        var combat = EnsureComp<CFCombatantComponent>(mob);

        foreach (var skill in feat.TrainedSkills)
        {
            if (!combat.TrainedSkills.Contains(skill.Id))
                combat.TrainedSkills.Add(skill.Id);
        }

        foreach (var lore in feat.Lores)
        {
            if (!combat.LoreNames.Contains(lore))
                combat.LoreNames.Add(lore);
        }

        if (adjustSpeed && feat.SpeedBonus > 0 && TryComp(mob, out MovementSpeedModifierComponent? movement))
        {
            combat.SpeedFeet += feat.SpeedBonus;
            var scale = feat.SpeedBonus / BaselineSpeedFeet;
            _speed.ChangeBaseSpeed(
                mob,
                movement.BaseWalkSpeed + 2.5f * scale,
                movement.BaseSprintSpeed + 4.5f * scale,
                movement.BaseAcceleration);
        }

        if (feat.NaturalDie > 0)
        {
            var attack = new CFGrantUnarmedAttack
            {
                Dice = Math.Max(1, feat.NaturalDice),
                Die = feat.NaturalDie,
                DamageType = feat.NaturalDamage,
                Finesse = feat.NaturalFinesse,
                Agile = feat.NaturalAgile,
            };
            var source = $"feat:{feat.ID}";
            TrackAttack(mob, source, attack);
            attack.Apply(EntityManager, new CFGrantArgs(mob, source));
        }

        Dirty(mob, combat);
        Dirty(mob, options);
        Apply(mob, feat.Grants, $"feat:{feat.ID}");
        ApplyOptionPicks(mob, feat.ID, feat.Choices);
    }

    /// <summary>Whether <see cref="ApplyFeat"/> has given this feat.</summary>
    public bool HasFeat(EntityUid mob, ProtoId<CFFeatPrototype> feat)
    {
        return CompOrNull<CFCharacterFeaturesComponent>(mob)?.Applied.Contains($"featTaken:{feat.Id}") == true;
    }

    /// <summary>Every class feature gained by <paramref name="level"/> that has not run yet.</summary>
    public void ApplyClassFeatures(EntityUid mob, CFClassPrototype cls, int level)
    {
        foreach (var feature in cls.Features)
        {
            if (feature.Level > level)
                continue;

            var source = $"class:{cls.ID}:{feature.Level}:{feature.Name}";
            if (ReversibleFeature(feature))
                EnsureComp<CFCharacterFeaturesComponent>(mob).ClassSources[source] = (cls, feature);
            Apply(mob, feature.Grants, source);
            if (feature.Choices.Count > 0)
                ApplyOptionPicks(mob, CFOptionChoices.FeatureSource(cls, feature));
        }
    }

    /// <summary>A subclass pick's level 1 grants, and every later feature of it reached by <paramref name="level"/>.</summary>
    public void ApplyClassChoice(EntityUid mob, CFClassChoicePrototype choice, int level)
    {
        Apply(mob, choice.Grants, $"choice:{choice.ID}");
        foreach (var feature in choice.Features)
        {
            if (feature.Level <= level)
                Apply(mob, feature.Grants, $"choice:{choice.ID}:{feature.Level}:{feature.Name}");
        }
    }

    public void RaiseProficiency(EntityUid mob, string proficiency, CFProficiencyRank rank, string source = "")
    {
        var combat = EnsureComp<CFCombatantComponent>(mob);
        // Keep weaker contributions too. They become visible again when mastery is removed.
        var ranks = EnsureComp<CFCharacterFeaturesComponent>(mob).ProficiencySources;
        if (!ranks.TryGetValue(proficiency, out var grants))
        {
            ranks[proficiency] = grants = new();
            if (combat.ProficiencyRanks.TryGetValue(proficiency, out var original))
                grants[""] = original;
        }
        if (rank > grants.GetValueOrDefault(source))
            grants[source] = rank;
        if (combat.ProficiencyRanks.GetValueOrDefault(proficiency) >= rank)
            return;

        combat.ProficiencyRanks[proficiency] = rank;
        Dirty(mob, combat);
    }

    /// <summary>What a Barbarian's instinct does to Rage. Only what is set changes.</summary>
    public void SetRage(EntityUid mob, int damage, int attackDie, string attackType)
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        if (damage > 0)
            options.RageDamage = damage;

        if (attackDie > 0)
        {
            options.RageAttackDie = attackDie;
            options.RageAttackType = attackType;
        }

        Dirty(mob, options);
    }

    public void AddFamiliarity(EntityUid mob, List<EntProtoId> weapons, List<ProtoId<CFTraitPrototype>> traits, bool favored = false)
    {
        var combat = EnsureComp<CFCombatantComponent>(mob);
        foreach (var weapon in weapons)
        {
            if (!combat.FamiliarWeapons.Contains(weapon))
                combat.FamiliarWeapons.Add(weapon);

            if (favored && !combat.FavoredWeapons.Contains(weapon))
                combat.FavoredWeapons.Add(weapon);
        }

        foreach (var trait in traits)
        {
            if (!combat.FamiliarWeaponTraits.Contains(trait))
                combat.FamiliarWeaponTraits.Add(trait);
        }

        Dirty(mob, combat);
    }

    public void GrantSense(EntityUid mob, CFSense sense, int rangeFeet = 0)
    {
        var senses = EnsureComp<CFSensesComponent>(mob);
        switch (sense)
        {
            case CFSense.DefyDarkness:
                senses.DefiesDarkness = true;
                goto case CFSense.GreaterDarkvision;
            case CFSense.GreaterDarkvision:
                senses.GreaterDarkvision = true;
                goto case CFSense.Darkvision;
            case CFSense.Darkvision:
                senses.Darkvision = true;
                RefreshVision(mob);
                break;
            case CFSense.LowLightVision:
                senses.LowLightVision = true;
                RefreshVision(mob);
                break;
            case CFSense.Smokeworker:
                senses.SeeThroughSmoke = true;
                break;
            case CFSense.Stormtossed:
                senses.SeeThroughRain = true;
                break;
            case CFSense.Scent:
                senses.ImpreciseFeet = Math.Max(senses.ImpreciseFeet, rangeFeet);
                EnsureComp<CFSmellerComponent>(mob);
                break;
            default:
                senses.ImpreciseFeet = Math.Max(senses.ImpreciseFeet, rangeFeet);
                break;
        }

        Dirty(mob, senses);
    }

    /// <summary>Keep the overlay in step with the senses used by lighting and stealth checks.</summary>
    public void RefreshVision(EntityUid mob)
    {
        if (EntityManager.System<Content.Shared.CF.Lighting.CFLightSystem>().SeesInDarkness(mob))
        {
            SetVision(mob, DarkvisionColor);
            return;
        }

        if (EntityManager.System<Content.Shared.CF.Lighting.CFLightSystem>().SeesInDimLight(mob))
        {
            SetVision(mob, LowLightColor);
            return;
        }

        if (!TryComp(mob, out CFVisionOverlayComponent? overlay))
            return;

        if (overlay.Original is { } original && TryComp(mob, out NightVisionComponent? vision))
        {
            (vision.Enabled, vision.Prioritized, vision.LightingColor, vision.NoiseAmount) = original;
            Dirty(mob, vision);
        }
        else
            RemComp<NightVisionComponent>(mob);

        RemComp<CFVisionOverlayComponent>(mob);
    }

    private void SetVision(EntityUid mob, Color color)
    {
        if (!TryComp(mob, out CFVisionOverlayComponent? overlay))
        {
            overlay = EnsureComp<CFVisionOverlayComponent>(mob);
            if (TryComp(mob, out NightVisionComponent? prior))
                overlay.Original = (prior.Enabled, prior.Prioritized, prior.LightingColor, prior.NoiseAmount);
        }

        var vision = EnsureComp<NightVisionComponent>(mob);
        vision.Enabled = true;
        vision.Prioritized = true;
        vision.LightingColor = color;
        vision.NoiseAmount = 0f;
        Dirty(mob, vision);
    }

    /// <summary>Adds a spell's action, if the character does not have it yet. False if the spell has no action entity.</summary>
    /// <param name="entry">
    /// The casting entry the spell is cast from (<see cref="CFCastingEntry.Id"/>). Empty for a spell given outside any
    /// entry. An action the character already has keeps the entry it has.
    /// </param>
    public bool GrantSpell(EntityUid mob, ProtoId<CFSpellPrototype> spell, string entry = "", string source = "")
    {
        var action = "CF" + spell.Id;
        if (!_prototypes.HasIndex<EntityPrototype>(action))
            return false;

        GrantAction(mob, action, source);
        if (entry.Length == 0)
            return true;

        foreach (var existing in _actions.GetActions(mob))
        {
            if (MetaData(existing).EntityPrototype?.ID != action
                || !TryComp(existing, out CFSpellComponent? data)
                || data.Entry.Length > 0)
            {
                continue;
            }

            data.Entry = entry;
            Dirty(existing.Owner, data);
        }

        return true;
    }

    public void AddFocusPoints(EntityUid mob, int count)
    {
        var pool = EnsureComp<CFFocusPoolComponent>(mob);
        pool.FocusPoints = Math.Min(CFFocusSystem.MaxFocusPoints, pool.FocusPoints + count);
        Dirty(mob, pool);
        GrantAction(mob, "CFActRefocus");
    }

    public void GrantFocusSpell(EntityUid mob, ProtoId<CFSpellPrototype> spell)
    {
        // The same spell from a second option adds no second Focus Point (Order Magic after the Untamed Form feat).
        foreach (var existing in _actions.GetActions(mob))
        {
            if (MetaData(existing).EntityPrototype?.ID == "CF" + spell.Id)
                return;
        }

        GrantSpell(mob, spell);
        AddFocusPoints(mob, 1);
    }

    /// <summary>Adds an action, unless another option has already granted it.</summary>
    public void GrantAction(EntityUid mob, EntProtoId action, string source = "")
    {
        foreach (var existing in _actions.GetActions(mob))
        {
            if (MetaData(existing).EntityPrototype?.ID != action.Id)
                continue;

            // An action found without a grant record belongs to another system.
            if (TryComp(mob, out CFCharacterFeaturesComponent? features)
                && features.ActionSources.TryGetValue(existing.Owner, out var grants))
                grants.Add(source);
            return;
        }

        if (_actions.AddAction(mob, action) is { } granted && (source.Length > 0 || RetrainableAction(action.Id)))
            EnsureComp<CFCharacterFeaturesComponent>(mob).ActionSources[granted] = new HashSet<string> { source };
    }

    /// <summary>Gives what the player chose for an option, once that option is gained.</summary>
    /// <param name="choices">The option's choices, so a cantrip pick can go into the casting entry its choice names.</param>
    public void ApplyOptionPicks(EntityUid mob, string source, IReadOnlyList<CFOptionChoice>? choices = null)
    {
        if (CFOptionChoices.IsTome(source))
            return;

        if (!TryComp(mob, out CFExperienceComponent? xp))
            return;

        // Which choice each slot of the option belongs to. A choice with a count of 2 fills two slots.
        var bySlot = new List<CFOptionChoice>();
        if (choices != null)
        {
            foreach (var choice in choices)
            {
                for (var i = 0; i < choice.Count; i++)
                {
                    bySlot.Add(choice);
                }
            }
        }

        foreach (var pick in xp.OptionPicks)
        {
            if (pick.Source != source)
                continue;

            if (pick.Value.StartsWith(CFOptionChoices.SignaturePrefix, StringComparison.Ordinal))
            {
                var signature = pick.Value[CFOptionChoices.SignaturePrefix.Length..];
                if (CFCastingEntries.TryMain(EntityManager, mob, out var book) && !book.SignatureSpells.Contains(signature))
                {
                    book.SignatureSpells.Add(signature);
                    CFCastingEntries.Dirty(EntityManager, mob);
                }

                continue;
            }

            if (source == "CFUnconventionalWeaponry" && pick.Value.StartsWith(CFOptionChoices.NamedPrefix, StringComparison.Ordinal))
            {
                var trained = EnsureComp<CFCombatantComponent>(mob);
                trained.UnconventionalWeapon = new EntProtoId(pick.Value[CFOptionChoices.NamedPrefix.Length..]);
                Dirty(mob, trained);
                continue;
            }

            // Read by the grant that asked for it, such as CFGrantChosen.
            if (pick.Value.StartsWith(CFOptionChoices.NamedPrefix, StringComparison.Ordinal))
                continue;

            if (_prototypes.HasIndex<CFSpellPrototype>(pick.Value))
            {
                var asked = pick.Slot >= 0 && pick.Slot < bySlot.Count ? bySlot[pick.Slot] : null;
                if (source is "CFAdaptedCantrip" or "CFAdaptiveAdept")
                {
                    if (!CFCastingEntries.TryMain(EntityManager, mob, out var caster))
                        continue;
                    if (_prototypes.Index<CFSpellPrototype>(pick.Value).Rank == 0)
                        GrantSpell(mob, pick.Value, caster.Id, $"feat:{source}");
                    else
                    {
                        caster.AdaptedSpell = pick.Value;
                        EntityManager.System<CFSpellbookSystem>().Learn(mob, pick.Value, caster.Id, 1);
                    }
                }
                else if (asked is { Kind: CFOptionChoiceKind.Spell })
                    EntityManager.System<CFSpellbookSystem>().Learn(mob, pick.Value, asked.Entry, Math.Max(1, asked.SpellRank));
                else
                    GrantSpell(mob, pick.Value, asked?.Entry ?? string.Empty);

                continue;
            }

            if (_prototypes.TryIndex(pick.Value, out CFFeatPrototype? feat))
            {
                ApplyFeat(mob, feat, adjustSpeed: false);
                continue;
            }

            // Read when it is needed, by CFClassChoices.KeyAbility.
            if (Enum.IsDefined(typeof(CFAbility), pick.Value))
                continue;

            // Read by CFGrantDomainSpell.
            if (_prototypes.HasIndex<CFDomainPrototype>(pick.Value))
                continue;

            // Read by CFGrantFavoredTerrain.
            if (Enum.IsDefined(typeof(Content.Shared.CF.Terrain.CFFavoredTerrain), pick.Value))
                continue;

            // Read by the grant that asked for it, such as CFGrantChosenResistance.
            if (_prototypes.HasIndex<CFDamageTypePrototype>(pick.Value))
                continue;

            if (pick.Value is "Fortitude" or "Reflex" or "Will" or "Perception")
            {
                RaiseProficiency(mob, pick.Value, CFProficiencyRank.Expert, source);
                continue;
            }

            if (_prototypes.HasIndex<CFLanguagePrototype>(pick.Value))
            {
                var languages = EnsureComp<CFLanguagesComponent>(mob);
                if (!languages.Known.Contains(pick.Value))
                {
                    languages.Known.Add(pick.Value);
                    Dirty(mob, languages);
                }

                continue;
            }

            if (Enum.IsDefined(typeof(CFWeaponGroup), pick.Value))
            {
                RaiseProficiency(mob, pick.Value, CFProficiencyRank.Master, source);
                continue;
            }

            var combat = EnsureComp<CFCombatantComponent>(mob);
            if (combat.TrainedSkills.Contains(pick.Value))
                continue;

            combat.TrainedSkills.Add(pick.Value);
            Dirty(mob, combat);
        }
    }

    /// <summary>A natural attack replaces the fist, but a smaller one does not replace a bigger one the character has.</summary>
    public void GrantUnarmedAttack(EntityUid mob, int dice, int die, string damageType, bool finesse, bool agile, int deadly = 0, string versatile = "")
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        if (die <= options.NaturalDie)
            return;

        options.NaturalDice = dice;
        options.NaturalDie = die;
        options.NaturalType = damageType;
        options.NaturalFinesse = finesse;
        options.NaturalAgile = agile;
        options.NaturalDeadly = deadly;
        options.NaturalVersatile = versatile;
        Dirty(mob, options);
    }

    /// <summary>Gives the natural attack the creature already has a trait, as Dogtooth Tengu makes the beak deadly.</summary>
    public void AddUnarmedTraits(EntityUid mob, int deadly, string versatile)
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        if (deadly > 0)
            options.NaturalDeadly = Math.Max(options.NaturalDeadly, deadly);

        if (versatile.Length > 0)
            options.NaturalVersatile = versatile;

        Dirty(mob, options);
    }

    /// <summary>The id a grant's source stores its option picks under: <c>heritage:X</c> and <c>feat:X</c> are <c>X</c>.</summary>
    public static string PickSource(string source)
    {
        // A class feature's grants run as class:Fighter:3:Name, and its picks are kept as class:Fighter:Name.
        var parts = source.Split(':');
        if (parts.Length >= 4 && parts[0] == "class" && int.TryParse(parts[2], out _))
            return $"class:{parts[1]}:{string.Join(':', parts[3..])}";

        foreach (var prefix in new[] { "heritage:", "feat:", "choice:", "ancestry:", "background:" })
        {
            if (source.StartsWith(prefix, StringComparison.Ordinal))
                return source[prefix.Length..];
        }

        return source;
    }

    /// <summary>What the player picked for an option, or null.</summary>
    public string? Pick(EntityUid mob, string source, int slot = 0)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp))
            return null;

        var id = PickSource(source);
        foreach (var pick in xp.OptionPicks)
        {
            if (pick.Source == id && pick.Slot == slot)
                return pick.Value;
        }

        return null;
    }

    /// <summary>Lights an action up on the action bar, or turns it off, by its prototype.</summary>
    public void SetActionToggled(EntityUid mob, EntProtoId action, bool toggled)
    {
        foreach (var existing in _actions.GetActions(mob))
        {
            if (MetaData(existing).EntityPrototype?.ID != action.Id)
                continue;

            _actions.SetToggled((existing, existing.Comp), toggled);
            return;
        }
    }

    public void SetPointMark(EntityUid mob, CFPointMark mark)
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        options.PointMark = mark;
        Dirty(mob, options);
    }

    /// <summary>
    /// The level of the option a grant came from: a feat's level, or the level in a class feature's source
    /// (<c>class:Fighter:3:Name</c>). Anything else, such as an ancestry or a heritage, is level 1.
    /// </summary>
    public int SourceLevel(string source)
    {
        var parts = source.Split(':');
        if (parts.Length >= 3 && int.TryParse(parts[2], out var level))
            return level;

        if (parts.Length == 2 && parts[0] == "feat" && _prototypes.TryIndex<CFFeatPrototype>(parts[1], out var feat))
            return feat.Level;

        return 1;
    }

    public void SetOption(EntityUid mob, CFCombatOption option, string source = "")
    {
        var options = EnsureComp<CFCombatOptionsComponent>(mob);
        if (SimpleOptions.TryGetValue(option, out var set))
        {
            var sources = EnsureComp<CFCharacterFeaturesComponent>(mob).OptionSources;
            if (!sources.TryGetValue(option, out var grants))
                sources[option] = grants = new();
            grants.Add(source);
            set(options, true);
            Dirty(mob, options);
            return;
        }

        switch (option)
        {
            case CFCombatOption.SneakAttack:
                options.SneakAttack = true;
                break;
            case CFCombatOption.CanRage:
                options.CanRage = true;
                break;
            case CFCombatOption.Flurry:
                options.Flurry = true;
                break;
            case CFCombatOption.PowerfulFist:
                options.PowerfulFist = true;
                break;
            case CFCombatOption.PanacheStyle:
                options.PanacheStyle = true;
                break;
            case CFCombatOption.Spellstrike:
                options.Spellstrike = true;
                break;
            case CFCombatOption.Devise:
                options.Devise = true;
                break;
            case CFCombatOption.Exploit:
                options.Exploit = true;
                break;
            case CFCombatOption.Anthem:
                options.Anthem = true;
                break;
            case CFCombatOption.RagingAthlete:
                options.RagingAthlete = true;
                break;
            case CFCombatOption.FlamboyantAthlete:
                options.FlamboyantAthlete = true;
                break;
            case CFCombatOption.RoughRider:
                options.RoughRider = true;
                break;
            case CFCombatOption.LargerThanLife:
                options.LargerThanLife = true;
                break;
            case CFCombatOption.NineLives:
                options.NineLives = true;
                break;
            case CFCombatOption.ToughToKill:
                options.ToughToKill = true;
                break;
            case CFCombatOption.StrongBlooded:
                options.StrongBlooded = true;
                break;
            case CFCombatOption.EasierBurning:
                options.PersistentFireDc = 10;
                break;
            case CFCombatOption.EasierBleeding:
                options.PersistentBleedDc = 10;
                break;
            case CFCombatOption.DefyDeath:
                options.DefyDeath = true;
                break;
            case CFCombatOption.Toughness:
                options.Toughness = true;
                break;
            case CFCombatOption.SecondWind:
                options.SecondWind = true;
                break;
            case CFCombatOption.ReactiveShield:
                options.ReactiveShield = true;
                break;
            case CFCombatOption.YoureNext:
                options.YoureNext = true;
                break;
            case CFCombatOption.TumbleBehind:
                options.TumbleBehind = true;
                break;
            case CFCombatOption.SnaggingStrike:
                options.SnaggingStrike = true;
                break;
            case CFCombatOption.ExactingStrike:
                options.ExactingStrike = true;
                break;
            case CFCombatOption.DoubleSlice:
                options.DoubleSlice = true;
                break;
            case CFCombatOption.TwinFeint:
                options.TwinFeint = true;
                break;
            case CFCombatOption.ScoundrelFeint:
                options.ScoundrelFeint = true;
                break;
            case CFCombatOption.DistractingFeint:
                options.DistractingFeint = true;
                break;
            case CFCombatOption.TwinDistraction:
                options.TwinDistraction = true;
                break;
            case CFCombatOption.CommunalHealing:
                options.CommunalHealing = true;
                break;
            case CFCombatOption.PanicTheDead:
                options.PanicTheDead = true;
                break;
            case CFCombatOption.SapLife:
                options.SapLife = true;
                break;
            case CFCombatOption.DirectedChannel:
                options.DirectedChannel = true;
                break;
            case CFCombatOption.PanacheDisarm:
                options.PanacheDisarm = true;
                break;
            case CFCombatOption.WitPanache:
                options.WitPanache = true;
                break;
            case CFCombatOption.RascalPanache:
                options.RascalPanache = true;
                break;
            case CFCombatOption.Battledancer:
                options.Battledancer = true;
                break;
            case CFCombatOption.FocusedFascination:
                options.FocusedFascination = true;
                break;
            case CFCombatOption.PanacheDiversion:
                options.PanacheDiversion = true;
                break;
            case CFCombatOption.FlyingBlade:
                options.FlyingBlade = true;
                break;
            case CFCombatOption.InstantBackup:
                options.InstantBackup = true;
                break;
            case CFCombatOption.CrossbowCrackShot:
                options.CrossbowCrackShot = true;
                break;
            case CFCombatOption.SwordAndPistol:
                options.SwordAndPistol = true;
                break;
            case CFCombatOption.DualWeaponReload:
                options.DualWeaponReload = true;
                break;
            case CFCombatOption.TakedownExpert:
                options.TakedownExpert = true;
                break;
            case CFCombatOption.SharedStratagem:
                options.SharedStratagem = true;
                break;
            case CFCombatOption.KeenRecollection:
                options.KeenRecollection = true;
                break;
            case CFCombatOption.ForensicMedicine:
                options.ForensicMedicine = true;
                break;
            case CFCombatOption.BomberField:
                options.BomberField = true;
                break;
            case CFCombatOption.ToxicologistField:
                options.ToxicologistField = true;
                break;
            case CFCombatOption.ChirurgeonField:
                options.ChirurgeonField = true;
                break;
            case CFCombatOption.FarLobber:
                options.FarLobber = true;
                break;
            case CFCombatOption.EnduringAlchemy:
                options.EnduringAlchemy = true;
                break;
            case CFCombatOption.InexorableIron:
                options.InexorableIron = true;
                break;
            case CFCombatOption.LaughingShadow:
                options.LaughingShadow = true;
                break;
            case CFCombatOption.BurningCascade:
                options.BurningCascade = true;
                break;
            case CFCombatOption.EsotericWarden:
                options.EsotericWarden = true;
                break;
            case CFCombatOption.DiverseLore:
                options.DiverseLore = true;
                break;
            case CFCombatOption.EsotericLore:
                options.EsotericLore = true;
                break;
            case CFCombatOption.Cruelty:
                options.Cruelty = true;
                break;
            case CFCombatOption.BlessedShield:
                options.BlessedShield = true;
                break;
            case CFCombatOption.VersatilePerformance:
                options.VersatilePerformance = true;
                break;
            case CFCombatOption.MedicineWithIntelligence:
                options.MedicineWithIntelligence = true;
                break;
            case CFCombatOption.ShieldedRecovery:
                options.ShieldedRecovery = true;
                break;
            case CFCombatOption.ArmorRegimentTraining:
                options.ArmorRegimentTraining = true;
                break;
            case CFCombatOption.ObservationalAnalysis:
                options.ObservationalAnalysis = true;
                break;
            case CFCombatOption.RapidAssessment:
                options.RapidAssessment = true;
                break;
            case CFCombatOption.Bodyguard:
                options.Bodyguard = true;
                break;
            case CFCombatOption.MasteryOfLifeAndDeath:
                options.MasteryOfLifeAndDeath = true;
                break;
            case CFCombatOption.InvertHarm:
                options.InvertHarm = true;
                break;
            case CFCombatOption.OverwhelmingHarm:
                options.OverwhelmingHarm = true;
                break;
            case CFCombatOption.ChanneledProtection:
                options.ChanneledProtection = true;
                break;
            case CFCombatOption.AnyWeaponSneak:
                options.AnyWeaponSneak = true;
                break;
            case CFCombatOption.PreyPrecision:
                options.PreyPrecision = true;
                break;
            case CFCombatOption.PreyFlurry:
                options.PreyFlurry = true;
                break;
            case CFCombatOption.PreyOutwit:
                options.PreyOutwit = true;
                break;
            case CFCombatOption.DenyAdvantage:
                options.DenyAdvantage = true;
                break;
            case CFCombatOption.DreadStriker:
                options.DreadStriker = true;
                break;
            case CFCombatOption.BrutalBeating:
                options.BrutalBeating = true;
                break;
            case CFCombatOption.UnbalancingBlow:
                options.UnbalancingBlow = true;
                break;
            case CFCombatOption.FarShot:
                options.FarShot = true;
                break;
            case CFCombatOption.StrongArm:
                options.StrongArm = true;
                break;
            case CFCombatOption.FreeStep:
                options.FreeStep = true;
                break;
            case CFCombatOption.FreeStepWithShield:
                options.FreeStepWithShield = true;
                break;
            case CFCombatOption.RagingThrower:
                options.RagingThrower = true;
                break;
            case CFCombatOption.CrushingGrab:
                options.CrushingGrab = true;
                break;
            case CFCombatOption.FinishingFollowThrough:
                options.FinishingFollowThrough = true;
                break;
            case CFCombatOption.StrategicStrike:
                options.StrategicStrike = true;
                break;
            case CFCombatOption.SorcerousPotency:
                options.SorcerousPotency = true;
                break;
            case CFCombatOption.PanacheManeuvers:
                options.PanacheManeuvers = true;
                break;
            case CFCombatOption.SlingerPrecision:
                options.SlingerPrecision = true;
                break;
            case CFCombatOption.PunishingShove:
                options.PunishingShove = true;
                break;
            case CFCombatOption.HumbleStrikes:
                options.HumbleStrikes = true;
                break;
            case CFCombatOption.DeadlySimplicity:
                options.DeadlySimplicity = true;
                break;
            case CFCombatOption.PowerfulShove:
                options.PowerfulShove = true;
                break;
            case CFCombatOption.AggressiveBlock:
                options.AggressiveBlock = true;
                break;
            case CFCombatOption.GuardedMovement:
                options.GuardedMovement = true;
                break;
            case CFCombatOption.DancingLeaf:
                options.DancingLeaf = true;
                break;
            case CFCombatOption.StunningBlows:
                options.StunningBlows = true;
                break;
            case CFCombatOption.ScalpelsPoint:
                options.ScalpelsPoint = true;
                break;
            case CFCombatOption.ElegantBuckler:
                options.ElegantBuckler = true;
                break;
            case CFCombatOption.ShieldWarfare:
                options.ShieldWarfare = true;
                break;
            case CFCombatOption.QuickTempered:
                options.QuickTempered = true;
                break;
            case CFCombatOption.SurpriseAttack:
                options.SurpriseAttack = true;
                break;
            case CFCombatOption.MastermindRecall:
                options.MastermindRecall = true;
                break;
            case CFCombatOption.MonsterWarden:
                options.MonsterWarden = true;
                break;
            case CFCombatOption.MasterMonsterHunter:
                options.MasterMonsterHunter = true;
                break;
            case CFCombatOption.ForestCover:
                options.ForestCover = true;
                break;
            case CFCombatOption.PhalanxFormation:
                options.PhalanxFormation = true;
                break;
            case CFCombatOption.MonsterHunter:
                options.MonsterHunter = true;
                break;
            case CFCombatOption.KnownWeaknesses:
                options.KnownWeaknesses = true;
                break;
            case CFCombatOption.EmotionalPush:
                options.EmotionalPush = true;
                break;
            case CFCombatOption.ThoughtformSummoning:
                options.ThoughtformSummoning = true;
                break;
            case CFCombatOption.EverReady:
                options.EverReady = true;
                break;
            case CFCombatOption.ReactionTime:
                options.ReactionTime = true;
                break;
            case CFCombatOption.GuardianArmor:
                options.GuardianArmor = true;
                break;
            case CFCombatOption.ImplementEmpowerment:
                options.ImplementEmpowerment = true;
                break;
            case CFCombatOption.ShieldImplement:
                options.ShieldImplement = true;
                break;
            case CFCombatOption.WeaponImplement:
                options.WeaponImplement = true;
                break;
            case CFCombatOption.SpiritStriking:
                options.SpiritStriking = true;
                break;
            case CFCombatOption.RunicOptimization:
                options.RunicOptimization = true;
                break;
            case CFCombatOption.MasterOverdrive:
                options.MasterOverdrive = true;
                break;
            case CFCombatOption.ExpertOverdrive:
                options.ExpertOverdrive = true;
                break;
            case CFCombatOption.HealingHands:
                options.HealingHands = true;
                break;
            case CFCombatOption.HarmingHands:
                options.HarmingHands = true;
                break;
            case CFCombatOption.ShakesOffFear:
                options.ShakesOffFear = true;
                break;
            case CFCombatOption.IgnoresArmorSpeed:
                options.IgnoresArmorSpeed = true;
                break;
            case CFCombatOption.FinesseDexterity:
                options.FinesseDexterity = true;
                break;
        }

        Dirty(mob, options);
    }
}
