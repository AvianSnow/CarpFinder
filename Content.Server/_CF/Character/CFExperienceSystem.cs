using Content.Server.CF.Companions;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Hazards;
using Content.Shared.CF.Preferences;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Character;

/// <summary>
/// Gives a company's characters the same XP. Anyone below that company's highest level gains double until they catch up.
/// </summary>
public sealed partial class CFExperienceSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private Content.Shared.CF.Party.CFPartySystem _party = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFLevelUpReportSystem _reports = default!;

    /// <summary>Every party with someone in it.</summary>
    public IEnumerable<string> Parties()
    {
        return _party.Parties();
    }

    public bool TryFindParty(string name, out string party)
    {
        foreach (var candidate in _party.Parties())
        {
            if (!string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                continue;

            party = candidate;
            return true;
        }

        party = string.Empty;
        return false;
    }

    /// <summary>Awards every character in the party. Returns how many gained XP, and how many of those were behind.</summary>
    public (int Count, int Behind) AwardParty(string party, int amount)
    {
        if (amount <= 0)
            return (0, 0);

        return AwardGroup(Companions(party), amount);
    }

    /// <summary>The characters of a party who can gain XP.</summary>
    private List<EntityUid> Companions(string party)
    {
        var members = new List<EntityUid>();
        foreach (var uid in _party.Members(party))
        {
            if (HasComp<CFExperienceComponent>(uid) && HasComp<CFCombatantComponent>(uid))
                members.Add(uid);
        }

        return members;
    }

    /// <summary>
    /// Awards every character in a group, such as those who cleared an adventure. A character behind the group's
    /// highest level gains double. Returns how many gained XP, and how many of those were behind.
    /// </summary>
    public (int Count, int Behind) AwardGroup(IReadOnlyList<EntityUid> members, int amount)
    {
        if (amount <= 0)
            return (0, 0);

        var partyLevel = 1;
        foreach (var uid in members)
            partyLevel = Math.Max(partyLevel, Comp<CFCombatantComponent>(uid).Level);

        var behind = 0;
        foreach (var uid in members)
        {
            var level = Comp<CFCombatantComponent>(uid).Level;
            var grant = amount;
            if (level < partyLevel)
            {
                grant = amount * 2;
                behind++;
            }

            AddXp(uid, grant);
        }

        return (members.Count, behind);
    }

    /// <summary>
    /// XP for overcoming a hazard, by its level against the party level (the highest level in the company).
    /// The whole company gets it. A creature with no company gets it alone. Hazards more than 4 levels
    /// below the party are worth nothing.
    /// </summary>
    public int AwardHazard(EntityUid user, int hazardLevel, bool complex)
    {
        CFExperienceAwards.TryHazard(complex, hazardLevel - PartyLevel(user), out var xp);
        return Award(user, xp);
    }

    /// <summary>XP for defeating a creature, by its level against the party level. Shared like hazard XP.</summary>
    public int AwardCreature(EntityUid user, int creatureLevel)
    {
        CFExperienceAwards.TryAdversary(creatureLevel - PartyLevel(user), out var xp);
        return Award(user, xp);
    }

    /// <summary>XP for an accomplishment, such as a finished quest. Shared with the party like hazard XP.</summary>
    public int AwardAccomplishment(EntityUid user, int xp)
    {
        return Award(user, xp);
    }

    private int PartyLevel(EntityUid user)
    {
        var partyLevel = CompOrNull<CFCombatantComponent>(user)?.Level ?? 1;
        foreach (var member in Companions(_party.PartyOf(user)))
        {
            partyLevel = Math.Max(partyLevel, Comp<CFCombatantComponent>(member).Level);
        }

        return partyLevel;
    }

    /// <summary>The user's party: its highest level, and how many characters are in it. Alone, a party of one.</summary>
    public (int Level, int Size) Party(EntityUid user)
    {
        return (PartyLevel(user), Math.Max(1, Companions(_party.PartyOf(user)).Count));
    }

    /// <summary>XP is shared with the party. A character in none earns it alone.</summary>
    private int Award(EntityUid user, int xp)
    {
        if (xp <= 0)
            return 0;

        var party = _party.PartyOf(user);
        if (party.Length > 0 && AwardParty(party, xp).Count > 0)
            return xp;

        AddXp(user, xp);
        return xp;
    }

    [SubscribeLocalEvent]
    private void OnCreatureDefeated(Entity<CFCombatantComponent> ent, ref CFCreatureDefeatedEvent args)
    {
        AwardCreature(args.Killer, args.Level);
    }

    [SubscribeLocalEvent]
    private void OnHazardDisarmed(Entity<CFHazardComponent> ent, ref CFHazardDisarmedEvent args)
    {
        AwardHazard(args.User, args.Level, args.Complex);
    }

    /// <summary>
    /// Adds XP. Reaching a level does not take it: the player picks it on the character sheet's Level Up tab, which
    /// sends <see cref="CFLevelUpRequestEvent"/>.
    /// </summary>
    public void AddXp(EntityUid mob, int amount)
    {
        if (amount <= 0 || !TryComp(mob, out CFExperienceComponent? xp) || !TryComp(mob, out CFCombatantComponent? combat))
            return;

        var couldBefore = xp.CanLevelUp(combat.Level);
        xp.Xp += amount;
        _popup.PopupEntity(Loc.GetString("cf-xp-gained", ("xp", amount)), mob, mob);
        if (!couldBefore && xp.CanLevelUp(combat.Level))
            _popup.PopupEntity(Loc.GetString("cf-xp-level-ready", ("level", combat.Level + 1)), mob, mob, PopupType.Large);

        Dirty(mob, xp);
    }

    /// <summary>
    /// XP for one character alone: nobody in its party shares it. With <paramref name="bypassModifiers"/> the amount
    /// is given as it is, which is what XP taken back out of a Phylactery needs. Without it, a character behind its
    /// party's highest level gains double, as it would from a shared award. Returns what was given.
    /// </summary>
    public int GrantSoloXp(EntityUid mob, int amount, bool bypassModifiers = true)
    {
        if (amount <= 0 || !TryComp(mob, out CFCombatantComponent? combat) || !HasComp<CFExperienceComponent>(mob))
            return 0;

        var grant = amount;
        if (!bypassModifiers && combat.Level < PartyLevel(mob))
            grant = (int) Math.Min((long) amount * 2, int.MaxValue);

        AddXp(mob, grant);
        return grant;
    }

    /// <summary>
    /// Takes the next level, if the character has the XP for it. <paramref name="picks"/> holds the player's picks for
    /// that level, from the Level Up tab. They came from a client, so only that level's are read and each is checked,
    /// as at spawn. With none, the character takes the picks it already has, which is what tests do.
    /// </summary>
    public bool TryLevelUp(EntityUid mob, CFCharacterBuildData? picks = null)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp)
            || !TryComp(mob, out CFCombatantComponent? combat)
            || !xp.CanLevelUp(combat.Level))
        {
            return false;
        }

        var level = combat.Level + 1;
        if (picks != null && xp.Build != null)
        {
            var before = xp.Build.Clone();
            var build = xp.Build.Clone();
            CFLevelUp.TakeLevel(_prototypes, build, picks, level);
            CFSkills.DropUnqualifiedFeats(_prototypes, build, xp.AncestryId);
            var modifiers = CompOrNull<CFAbilityScoreComponent>(mob)?.AbilityModifiers ?? new Dictionary<CFAbility, int>();

            // Picks left open are skipped, not refused, so the player is never stuck. Each time, a report says why.
            var known = CompOrNull<CFLanguagesComponent>(mob)?.Known;
            var unfilled = CFLevelUp.UnfilledSlots(_prototypes, build, xp.AncestryId, level, modifiers, known);
            _reports.Report(mob, level, unfilled, before, picks, build, xp.AncestryId, modifiers);

            _spawn.CopyLevelPicks(mob, xp, build, xp.AncestryId, modifiers);
        }
        else if (xp.Build != null)
        {
            xp.Build.Level = level;
        }

        xp.Xp -= CFExperienceComponent.XpPerLevel;
        LevelUp(mob, combat, xp);
        Dirty(mob, xp);
        return true;
    }

    /// <summary>Adds XP and takes every level it pays for, with the picks the character already has.</summary>
    public void AddXpAndLevelUp(EntityUid mob, int amount)
    {
        AddXp(mob, amount);
        while (TryLevelUp(mob))
        {
        }
    }

    [SubscribeNetworkEvent]
    private void OnLevelUpRequest(CFLevelUpRequestEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } mob)
            return;

        TryLevelUp(mob, msg.Build);
    }

    private void LevelUp(EntityUid mob, CFCombatantComponent combat, CFExperienceComponent xp)
    {
        combat.Level++;
        var constitutionRaised = ApplyLevelChoices(mob, combat, xp);
        var gain = 1;
        CFClassPrototype? cls = null;
        if (combat.ClassId != null && _prototypes.TryIndex(combat.ClassId, out cls))
        {
            var con = TryComp(mob, out CFAbilityScoreComponent? scores)
                ? scores.GetModifier(CFAbility.Constitution)
                : 0;
            gain = Math.Max(1, cls.HitPoints + con);
        }

        gain += combat.BonusHpPerLevel;

        // Constitution counts for every level, so a rise pays back the earlier ones too.
        if (constitutionRaised)
            gain += combat.Level - 1;

        combat.MaxHp += gain;
        combat.CurrentHp += gain;
        Dirty(mob, combat);

        foreach (var featId in FeatsAt(xp, combat.Level))
        {
            if (featId != null && _prototypes.TryIndex(featId, out CFFeatPrototype? feat))
                _spawn.ApplyFeat(mob, feat);
        }

        if (cls != null)
        {
            _spawn.GrowSpellbook(mob, cls, combat.Level, xp);
            _features.ApplyClassFeatures(mob, cls, combat.Level);
        }

        foreach (var choiceId in xp.ClassChoices)
        {
            if (_prototypes.TryIndex(choiceId, out CFClassChoicePrototype? choice))
                _features.ApplyClassChoice(mob, choice, combat.Level);
        }

        _spawn.RefreshArmorClass(mob);
        if (xp.Build != null)
            _spawn.EnsureCompanion(mob, xp.Build, combat.Level);

        _companions.MatchOwnerLevel(mob, combat);
        _popup.PopupEntity(Loc.GetString("cf-xp-level", ("level", combat.Level)), mob, mob);
    }

    /// <summary>The skill increase and boosts picked in the lobby for this level. True if Constitution went up.</summary>
    private bool ApplyLevelChoices(EntityUid mob, CFCombatantComponent combat, CFExperienceComponent xp)
    {
        var increase = combat.Level switch
        {
            3 => xp.SkillIncreaseLevel3,
            5 => xp.SkillIncreaseLevel5,
            _ => null,
        };

        if (!string.IsNullOrEmpty(increase))
            combat.SkillIncreases.Add(increase);

        if (xp.BonusSkillIncreases.TryGetValue(combat.Level, out var bonusIncrease))
            combat.SkillIncreases.Add(bonusIncrease);

        if (combat.Level != 5 || !TryComp(mob, out CFAbilityScoreComponent? abilities))
            return false;

        var constitutionRaised = false;
        var intelligenceRaised = false;
        foreach (var ability in xp.AbilityBoostsLevel5)
        {
            if (!CFAttributeMath.TryLevelBoost(abilities.AbilityModifiers, ability))
                continue;

            constitutionRaised |= ability == CFAbility.Constitution;
            intelligenceRaised |= ability == CFAbility.Intelligence;
        }

        // Each point of Intelligence is a language, so a higher modifier teaches one more.
        if (intelligenceRaised && xp.LanguageLevel5 is { } language)
        {
            var languages = EnsureComp<CFLanguagesComponent>(mob);
            if (!languages.Known.Contains(language))
            {
                languages.Known.Add(language);
                Dirty(mob, languages);
            }
        }

        Dirty(mob, abilities);
        return constitutionRaised;
    }

    private static List<string> FeatsAt(CFExperienceComponent xp, int level)
    {
        var feats = new List<string>();
        string? id = level switch
        {
            1 => null,
            2 => xp.ClassFeatLevel2,
            4 => xp.ClassFeatLevel4,
            5 => xp.AncestryFeatLevel5,
            _ => null,
        };

        if (level == 1)
        {
            if (!string.IsNullOrEmpty(xp.AncestryFeat))
                feats.Add(xp.AncestryFeat);
            if (!string.IsNullOrEmpty(xp.ClassFeat))
                feats.Add(xp.ClassFeat);
            return feats;
        }

        if (!string.IsNullOrEmpty(id))
            feats.Add(id);

        var general = level switch
        {
            2 => xp.SkillFeatLevel2,
            3 => xp.GeneralFeatLevel3,
            4 => xp.SkillFeatLevel4,
            _ => null,
        };

        if (!string.IsNullOrEmpty(general))
            feats.Add(general);

        if (xp.BonusSkillFeats.TryGetValue(level, out var bonus))
            feats.Add(bonus);

        var archetype = level switch
        {
            2 => xp.ArchetypeFeatLevel2,
            4 => xp.ArchetypeFeatLevel4,
            _ => null,
        };

        if (!string.IsNullOrEmpty(archetype))
            feats.Add(archetype);

        return feats;
    }
}
