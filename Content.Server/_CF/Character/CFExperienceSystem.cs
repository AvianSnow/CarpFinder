using Content.Shared.SSDIndicator;
using Content.Server.CF.Party;
using Content.Server.CF.Companions;
using Content.Shared.CF;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Hazards;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Character;

/// <summary>
/// Gives a company's characters the same XP. Anyone below that company's highest level gains double until they catch up.
/// An award for a kill, a hazard or a quest goes to the party members near it (<see cref="Recipients"/>), is worked out
/// from their highest level, and shrinks for a party larger than four (<see cref="CFExperienceAwards.PartySizeMultiplier"/>).
/// </summary>
public sealed partial class CFExperienceSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private Content.Shared.CF.Party.CFPartySystem _party = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFCompanionCallSystem _calls = default!;
    [Dependency] private CFLevelUpReportSystem _reports = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFPartyMenuServerSystem _partyMenu = default!;

    private int _voyages;

    /// <summary>Makes these the crew of one airship, until any of them flies with another.</summary>
    public void SignOn(IReadOnlyCollection<EntityUid> characters)
    {
        _voyages++;
        foreach (var uid in characters)
        {
            EnsureComp<CFCrewComponent>(uid).Voyage = _voyages;
        }
    }

    private int? Crew(EntityUid uid)
    {
        return CompOrNull<CFCrewComponent>(uid)?.Voyage;
    }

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
    /// XP for overcoming a hazard, by its level against the party level (the highest level among those who share it).
    /// Hazards more than 4 levels below the party are worth nothing. Returns what each character got.
    /// </summary>
    public int AwardHazard(EntityUid user, int hazardLevel, bool complex)
    {
        return Award(user, partyLevel => CFExperienceAwards.HazardXp(complex, hazardLevel - partyLevel));
    }

    /// <summary>XP for defeating a creature, by its level against the party level. Shared like hazard XP.</summary>
    public int AwardCreature(EntityUid user, int creatureLevel)
    {
        return Award(user, partyLevel => CFExperienceAwards.CreatureXp(creatureLevel - partyLevel));
    }

    /// <summary>XP for a quest of this level and tier, against the party level. Shared like hazard XP.</summary>
    public int AwardQuest(EntityUid user, int questLevel, CFQuestTier tier)
    {
        return Award(user, partyLevel => CFExperienceAwards.QuestXp(tier, questLevel - partyLevel));
    }

    /// <summary>A fixed accomplishment award, shared like hazard XP. The party share still applies.</summary>
    public int AwardAccomplishment(EntityUid user, int xp)
    {
        return Award(user, _ => xp);
    }

    private int PartyLevel(EntityUid user)
    {
        var partyLevel = CompOrNull<CFCombatantComponent>(user)?.Level ?? 1;
        foreach (var member in Group(user))
        {
            partyLevel = Math.Max(partyLevel, Comp<CFCombatantComponent>(member).Level);
        }

        return partyLevel;
    }

    /// <summary>
    /// Who <paramref name="user"/> goes adventuring with: the airship crew it flew with, those of them alive and not
    /// away from the game. With no crew, a party players made is its members wherever they are, and a job's party, which
    /// holds everyone who never made another, is only those near.
    /// </summary>
    private List<EntityUid> Group(EntityUid user)
    {
        var owner = _party.OwnerOf(user);
        if (Crew(owner) is not { } voyage)
        {
            var party = _party.PartyOf(owner);
            return _partyMenu.JobParty(party) == null ? Companions(party) : Recipients(user);
        }

        var crew = new List<EntityUid>();
        var query = EntityQueryEnumerator<CFCrewComponent>();
        while (query.MoveNext(out var uid, out var signed))
        {
            if (signed.Voyage != voyage || !CanGain(uid))
                continue;

            if (uid == owner || !_mobState.IsDead(uid) && !(TryComp(uid, out SSDIndicatorComponent? ssd) && ssd.IsSSD))
                crew.Add(uid);
        }

        return crew;
    }

    /// <summary>
    /// The user's <see cref="Group"/>: its highest level, and how many characters are in it. Alone, a party of one.
    /// Encounter building reads this; awards use <see cref="Recipients"/>.
    /// </summary>
    public (int Level, int Size) Party(EntityUid user)
    {
        return (PartyLevel(user), Math.Max(1, Group(user).Count));
    }

    /// <summary>
    /// Who shares an award earned by <paramref name="user"/>: the character who earned it (the owner, when a
    /// companion, summon or thrall did the deed) and every living member of its party within
    /// <c>cf.xp_share_range</c> tiles of <paramref name="user"/> on the same map. Members elsewhere neither gain nor
    /// count toward the party's size. In a job's party only those of the same airship crew count.
    /// </summary>
    public List<EntityUid> Recipients(EntityUid user)
    {
        var recipients = new List<EntityUid>();
        var owner = _party.OwnerOf(user);
        if (CanGain(owner))
            recipients.Add(owner);

        var party = _party.PartyOf(owner);
        if (party.Length == 0)
            return recipients;

        var origin = _transform.GetMapCoordinates(user);
        var range = _config.GetCVar(CFCVars.XpShareRange);
        var crews = _partyMenu.JobParty(party) != null;
        foreach (var member in Companions(party))
        {
            if (member == owner || _mobState.IsDead(member) || crews && Crew(member) != Crew(owner))
                continue;

            var position = _transform.GetMapCoordinates(member);
            if (position.MapId != origin.MapId || (position.Position - origin.Position).Length() > range)
                continue;

            recipients.Add(member);
        }

        return recipients;
    }

    /// <summary>Each character's share of an award in a party of <paramref name="size"/>, by the cvars.</summary>
    public double PartyShare(int size)
    {
        return CFExperienceAwards.PartySizeMultiplier(size,
            CFExperienceAwards.ParseScaling(_config.GetCVar(CFCVars.XpPartyScaling)),
            _config.GetCVar(CFCVars.XpPartyBaseline),
            _config.GetCVar(CFCVars.XpPartyFlatPercent),
            _config.GetCVar(CFCVars.XpPartyMinPercent));
    }

    private bool CanGain(EntityUid uid)
    {
        return HasComp<CFExperienceComponent>(uid) && HasComp<CFCombatantComponent>(uid);
    }

    /// <summary>
    /// Finds who shares an award, works out its XP from their highest level, takes the party share, and gives it,
    /// double to anyone behind. Returns what each character got before that doubling.
    /// </summary>
    private int Award(EntityUid user, Func<int, int> xpAtPartyLevel)
    {
        var recipients = Recipients(user);
        if (recipients.Count == 0)
            return 0;

        var partyLevel = 1;
        foreach (var uid in recipients)
        {
            partyLevel = Math.Max(partyLevel, Comp<CFCombatantComponent>(uid).Level);
        }

        var xp = CFExperienceAwards.Scale(xpAtPartyLevel(partyLevel), PartyShare(recipients.Count));
        AwardGroup(recipients, xp);
        return xp;
    }

    [SubscribeLocalEvent]
    private void OnCreatureDefeated(Entity<CFCombatantComponent> ent, ref CFCreatureDefeatedEvent args)
    {
        if (!HasComp<CFWorthNoXpComponent>(ent))
            AwardCreature(args.Killer, args.Level);

        // Only one system may answer the event on the creature, so whatever else counts kills hears it from here.
        var slain = new CFCreatureSlainEvent(ent, args.Killer, args.Level);
        RaiseLocalEvent(ref slain);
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
            if (level >= 6)
                ValidatePicks(build, xp.AncestryId, level);
            else
                _spawn.CheckEarlyFeats(build, xp.AncestryId);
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

    private void ValidatePicks(CFCharacterBuildData build, string? ancestryId, int level)
    {
        foreach (var slot in CFLevelUp.SlotsAt(_prototypes, build, level))
        {
            if (CFLevelUp.Pick(build, slot, level) is not { } id)
                continue;

            // Check without the candidate. Otherwise a duplicate can hide the earlier copy.
            CFLevelUp.SetPick(build, slot, level, null);
            var allowed = slot is CFLevelSlot.SkillIncrease or CFLevelSlot.BonusSkillIncrease
                ? CFLevelUp.SkillOptions(_prototypes, build, ancestryId, level).Exists(skill => skill.ID == id)
                : CFLevelUp.FeatOptions(_prototypes, build, ancestryId, slot, level).Exists(feat => feat.ID == id);
            if (allowed)
                CFLevelUp.SetPick(build, slot, level, id);
        }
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

        // A feat that gives a pet brings up the button to choose it from.
        _calls.Refresh(mob);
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
            7 or 9 when xp.Build != null => CFLevelUp.Pick(xp.Build, CFLevelSlot.SkillIncrease, combat.Level),
            _ => null,
        };

        // Skilled Human raises the validated heritage pick before the player spends this level's increase.
        if (combat.Level == 5 && xp.OptionPicks.Find(pick => pick.Source == "SkilledHuman" && pick.Slot == 0) is { } skilled
            && CFDefense.PermanentSkillRank(_prototypes, combat, skilled.Value) < CFProficiencyRank.Expert)
            combat.SkillIncreases.Add(skilled.Value);

        // Do not bank a wasted early increase for an automatic promotion at level 7.
        var limit = combat.Level >= 7 ? CFProficiencyRank.Master : CFProficiencyRank.Expert;
        if (!string.IsNullOrEmpty(increase) && CFDefense.PermanentSkillRank(_prototypes, combat, increase) < limit)
            combat.SkillIncreases.Add(increase);

        if (xp.BonusSkillIncreases.TryGetValue(combat.Level, out var bonusIncrease)
            && CFDefense.PermanentSkillRank(_prototypes, combat, bonusIncrease) < limit)
            combat.SkillIncreases.Add(bonusIncrease);

        if (combat.Level is not (5 or 10) || !TryComp(mob, out CFAbilityScoreComponent? abilities))
            return false;

        var boosts = xp.AbilityBoostsLevel5;
        var languagePick = xp.LanguageLevel5;
        if (combat.Level == 10)
        {
            if (xp.Build == null)
                return false;

            boosts = xp.Build.AbilityBoostsLevel10;
            languagePick = CFLevelUp.BoostLanguage(_prototypes, xp.Build, xp.AncestryId, abilities.AbilityModifiers);
        }

        var constitutionRaised = false;
        var intelligenceRaised = false;
        foreach (var ability in boosts)
        {
            var completes = combat.Level == 10 && xp.Build?.PartialBoosts.Contains(ability) == true;
            if (!CFAttributeMath.TryLevelBoost(abilities.AbilityModifiers, ability, completes))
            {
                if (combat.Level == 5)
                    xp.Build?.PartialBoosts.Add(ability);
                continue;
            }

            constitutionRaised |= ability == CFAbility.Constitution;
            intelligenceRaised |= ability == CFAbility.Intelligence;
        }

        // Each point of Intelligence is a language, so a higher modifier teaches one more.
        if (intelligenceRaised && languagePick is { } language)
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
        if (level >= 6 && xp.Build != null)
        {
            foreach (var (at, _, feat) in xp.Build.LaterFeats(level))
            {
                if (at == level)
                    feats.Add(feat);
            }
        }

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

/// <summary>
/// Broadcast when <see cref="Killer"/> has defeated <see cref="Target"/> and its XP is given, for anything that counts
/// kills, such as a kill quest.
/// </summary>
[ByRefEvent]
public readonly record struct CFCreatureSlainEvent(EntityUid Target, EntityUid Killer, int Level);
