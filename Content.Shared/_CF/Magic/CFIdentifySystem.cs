using System.Linq;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Magic;

/// <summary>
/// Identify Magic (Player Core), from the Identify Magic button in a magic item's examine text. Ours takes 3 actions,
/// where the rules take 10 minutes. Until a character has identified an item, an uncommon or rare one shows only a
/// generic description, and none shows what it heals or which runes it carries.
/// </summary>
public sealed partial class CFIdentifySystem : EntitySystem
{
    /// <summary>Our homebrew: 3 actions in place of 10 minutes.</summary>
    public const int ActionCost = 3;

    /// <summary>How much harder magic of another tradition is to identify. The rules leave it to the GM.</summary>
    public const int OtherTraditionDc = 5;

    private static readonly ProtoId<CFTraitPrototype> Cursed = "Cursed";
    private static readonly ProtoId<CFTraitPrototype>[] Oddities = { "Mental", "Possession", "Prediction", "Scrying" };

    private bool IsCursed(EntityUid item) =>
        TryComp(item, out CFTraitComponent? traits) && traits.HasTrait(Cursed);

    private const char KindSeparator = '|';

    private static readonly (string Skill, CFAbility Ability, string Tradition)[] Skills =
    {
        ("Arcana", CFAbility.Intelligence, "Arcane"),
        ("Nature", CFAbility.Wisdom, "Primal"),
        ("Occultism", CFAbility.Intelligence, "Occult"),
        ("Religion", CFAbility.Wisdom, "Divine"),
    };

    private static readonly ProtoId<CFHeritagePrototype> SeerElf = "SeerElf";
    [Dependency] private CFBonusSystem _bonuses = default!;

    private static readonly ProtoId<TagPrototype> PotionTag = "CFPotion";
    private static readonly ProtoId<TagPrototype> MagicalTag = "CFMagical";
    private static readonly ProtoId<CFTraitPrototype> MagicalTrait = "Magical";

    // Fundamental rune levels by grade, from Player Core and GM Core. Index 0 is no rune.
    private static readonly int[] WeaponPotencyLevel = { 0, 2, 10, 16 };
    private static readonly int[] StrikingLevel = { 0, 4, 12, 19 };
    private static readonly int[] ArmorPotencyLevel = { 0, 5, 11, 18 };
    private static readonly int[] ResilientLevel = { 0, 8, 14, 20 };
    private static readonly int[] ReinforcingLevel = { 0, 4, 7, 10 };

    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CFMagicSenseSystem _magic = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    /// <summary>
    /// Whether this examiner sees an item as it is: anything that is not magical, anything examined by someone who
    /// is not a character (a ghost, an admin), and any magic the character has identified, rightly or not.
    /// </summary>
    public bool Knows(EntityUid examiner, EntityUid item)
    {
        // Anyone can see the teeth and scales in gear worked with monster parts.
        return !HasComp<CFCombatantComponent>(examiner) || !CanIdentify(item) || Believed(examiner, item) != null
               || HasComp<Content.Shared.CF.MonsterGear.CFMonsterGearComponent>(item);
    }

    /// <summary>What the character believes the item is, as a kind, or null when it has not identified it.</summary>
    public string? Believed(EntityUid examiner, EntityUid item)
    {
        return TryComp(examiner, out CFMagicKnowledgeComponent? knowledge)
               && knowledge.Known.TryGetValue(KindOf(item), out var believed)
            ? believed
            : null;
    }

    /// <summary>
    /// The kind of item: its prototype, and any runes etched on it. Two +1 striking longswords are one kind.
    /// </summary>
    public string KindOf(EntityUid item)
    {
        var kind = MetaData(item).EntityPrototype?.ID ?? string.Empty;
        if (TryComp(item, out CFWeaponRunesComponent? weapon)
            && (weapon.Potency > 0 || weapon.Striking > 0 || weapon.Property.Count > 0))
        {
            var runes = new List<string> { weapon.Potency.ToString(), weapon.Striking.ToString() };
            foreach (var rune in weapon.Property.Take(Math.Clamp(weapon.Potency, 0, 3)))
            {
                runes.Add(rune.Id);
            }

            kind += KindSeparator + "w:" + string.Join(',', runes);
        }

        if (TryComp(item, out CFArmorRunesComponent? armor) && (armor.Potency > 0 || armor.Resilient > 0))
        {
            kind += KindSeparator + "a:" + armor.Potency + "," + armor.Resilient;
            foreach (var rune in armor.Property.Take(Math.Clamp(armor.Potency, 0, 3)))
            {
                kind += "," + rune.Id;
            }
        }

        if (TryComp(item, out CFAccessoryRuneComponent? accessory))
            kind += KindSeparator + "x:0,0," + accessory.Rune.Id;

        if (TryComp(item, out CFReinforcingRuneComponent? reinforcing))
            kind += KindSeparator + "s:0," + reinforcing.Grade;

        // A cursed and an ordinary copy of an otherwise identical item are different discoveries.
        return IsCursed(item) ? kind + KindSeparator + "c" : kind;
    }

    /// <summary>Forgets every failed attempt, so the character can try those items again. A long rest calls it.</summary>
    public void ForgetFailures(EntityUid mob)
    {
        if (!TryComp(mob, out CFMagicKnowledgeComponent? knowledge) || knowledge.Failed.Count == 0)
            return;

        knowledge.Failed.Clear();
        Dirty(mob, knowledge);
    }

    /// <summary>
    /// The DC for the item's level and rarity. A rune raises the level to the rune's when that is higher.
    /// </summary>
    public int Dc(EntityUid item)
    {
        var itemComp = CompOrNull<CFItemComponent>(item);
        var level = itemComp?.Level ?? 0;
        if (TryComp(item, out CFWeaponRunesComponent? weapon))
        {
            level = Math.Max(level, WeaponPotencyLevel[Math.Clamp(weapon.Potency, 0, 3)]);
            level = Math.Max(level, StrikingLevel[Math.Clamp(weapon.Striking, 0, 3)]);
            foreach (var id in weapon.Property)
            {
                if (_prototypes.TryIndex(id, out var rune))
                    level = Math.Max(level, rune.Level);
            }
        }

        if (TryComp(item, out CFArmorRunesComponent? armor))
        {
            level = Math.Max(level, ArmorPotencyLevel[Math.Clamp(armor.Potency, 0, 3)]);
            level = Math.Max(level, ResilientLevel[Math.Clamp(armor.Resilient, 0, 3)]);
            foreach (var id in armor.Property)
            {
                if (_prototypes.TryIndex(id, out var rune))
                    level = Math.Max(level, rune.Level);
            }
        }

        if (TryComp(item, out CFAccessoryRuneComponent? accessory) && _prototypes.TryIndex(accessory.Rune, out var worn))
            level = Math.Max(level, worn.Level);

        if (TryComp(item, out CFReinforcingRuneComponent? reinforcing))
            level = Math.Max(level, ReinforcingLevel[Math.Clamp(reinforcing.Grade, 0, 3)]);

        return CFCraftingRules.Dc(level, itemComp?.Rarity ?? CFRarity.Common);
    }

    /// <summary>
    /// Three actions and a secret check with the best of Arcana, Nature, Occultism and Religion the character is
    /// trained in, against the item's DC, 5 higher when the item has a tradition the skill does not match.
    /// A success identifies the kind of item for good. A failure keeps the character from trying that kind again
    /// until its next long rest. A critical failure identifies it as something else, and reads just like a success.
    /// </summary>
    public CFDegree? TryIdentify(EntityUid user, EntityUid item)
    {
        if (!_net.IsServer
            || IsAlchemy(item) || !_magic.IsMagical(item)
            || !TryComp(user, out CFCombatantComponent? combat)
            || !TryComp(user, out CFAbilityScoreComponent? abilities))
        {
            return null;
        }

        var kind = KindOf(item);
        var knowledge = EnsureComp<CFMagicKnowledgeComponent>(user);
        if (knowledge.Known.ContainsKey(kind))
            return null;

        if (knowledge.Failed.Contains(kind))
        {
            _popup.PopupEntity(Loc.GetString("cf-identify-failed-today"), user, user);
            return null;
        }

        if (!TryBestSkill(user, combat, abilities, item, out var skill, out var ability, out var harder))
        {
            _popup.PopupEntity(Loc.GetString("cf-identify-untrained"), user, user);
            return null;
        }

        if (!_actions.TrySpendActions(user, IdentifyCost(user, skill)))
            return null;

        var degree = _conditions.RollSkillAgainst(user, skill, ability, Dc(item) + harder, out _,
            itemBonus: IdentifyBonus(user, skill, item), secret: true);
        if (degree == CFDegree.CriticalFailure && CompOrNull<CFCombatOptionsComponent>(user)?.AssuredIdentification == true)
            degree = CFDegree.Failure;
        switch (degree)
        {
            case CFDegree.CriticalSuccess:
                knowledge.ExaminedForCurses.Add(kind);
                goto case CFDegree.Success;
            case CFDegree.Success:
                knowledge.Known[kind] = kind;
                break;
            case CFDegree.Failure:
                knowledge.Failed.Add(kind);
                break;
            default:
                knowledge.Known[kind] = Misidentify(item, kind);
                break;
        }

        Dirty(user, knowledge);

        var text = degree == CFDegree.Failure
            ? Loc.GetString("cf-identify-failure")
            : Loc.GetString("cf-identify-success", ("name", NameOf(knowledge.Known[kind])));
        _popup.PopupEntity(text, user, user);
        return degree;
    }

    // The ordinary examination already takes three actions in CarpFinder.
    public int IdentifyCost(EntityUid user, string skill)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.QuickIdentification != true
            || !TryComp(user, out CFCombatantComponent? combat))
            return ActionCost;
        return CFDefense.SkillRank(_prototypes, combat, skill) >= CFProficiencyRank.Master ? 1 : 2;
    }

    /// <summary>A Seer Elf's circumstance bonus applies to Identify Magic and magical Decipher Writing only.</summary>
    public int SeerBonus(EntityUid user, string skill)
    {
        if (CompOrNull<CFExperienceComponent>(user)?.Build?.Heritage != SeerElf)
            return 0;
        return _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill, circumstanceFloor: 1)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill);
    }

    /// <summary>Oddity Identification: +2 circumstance to Occultism on magic of minds, possession, prediction or scrying.</summary>
    public int IdentifyBonus(EntityUid user, string skill, EntityUid item)
    {
        var seer = SeerBonus(user, skill);
        if (skill != "Occultism" || CompOrNull<CFCombatOptionsComponent>(user)?.OddityIdentification != true
            || !TryComp(item, out CFTraitComponent? traits) || !Array.Exists(Oddities, trait => traits.HasTrait(trait)))
            return seer;

        return Math.Max(seer, _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill, circumstanceFloor: 2)
            - _bonuses.Total(user, CFBonusStat.SkillChecks, skill: skill));
    }

    private bool TryBestSkill(
        EntityUid user,
        CFCombatantComponent combat,
        CFAbilityScoreComponent abilities,
        EntityUid item,
        out string skill,
        out CFAbility ability,
        out int harder)
    {
        skill = string.Empty;
        ability = CFAbility.Intelligence;
        harder = 0;

        var traits = CompOrNull<CFTraitComponent>(item);
        string? tradition = null;
        foreach (var option in Skills)
        {
            if (traits != null && traits.HasTrait(option.Tradition))
                tradition = option.Tradition;
        }

        var best = int.MinValue;

        // Crafter's Appraisal: how an item was made says what it does, whatever its tradition.
        if (CompOrNull<CFCombatOptionsComponent>(user)?.CraftersAppraisal == true
            && CFDefense.CanAttemptTrainedAction(_prototypes, combat, "Crafting"))
        {
            skill = "Crafting";
            best = CFDefense.SkillModifier(_prototypes, combat, abilities, skill, ability,
                _conditions.SkillBonus(user, skill) + SeerBonus(user, skill));
        }

        foreach (var option in Skills)
        {
            if (!CFDefense.CanAttemptTrainedAction(_prototypes, combat, option.Skill))
                continue;

            var extra = tradition != null && tradition != option.Tradition ? OtherTraditionDc : 0;
            var modifier = CFDefense.SkillModifier(_prototypes, combat, abilities, option.Skill, option.Ability,
                _conditions.SkillBonus(user, option.Skill) + IdentifyBonus(user, option.Skill, item)) - extra;
            if (modifier <= best)
                continue;

            best = modifier;
            skill = option.Skill;
            ability = option.Ability;
            harder = extra;
        }

        return best != int.MinValue;
    }

    /// <summary>
    /// What a critical failure believes the item is. A runed item keeps its shape and gets other runes. Anything
    /// else becomes another magic item of the same sort, a potion for a potion. With nothing to mistake it for, the
    /// character learns the truth.
    /// </summary>
    private string Misidentify(EntityUid item, string kind)
    {
        var proto = ProtoOf(kind);
        if (TryComp(item, out CFWeaponRunesComponent? weapon)
            && (weapon.Potency > 0 || weapon.Striking > 0 || weapon.Property.Count > 0))
        {
            var potency = _random.Next(1, 4);
            var striking = weapon.Striking > 0 ? 0 : 1;
            var runes = new List<string> { potency.ToString(), striking.ToString() };
            var others = _prototypes.EnumeratePrototypes<CFPropertyRunePrototype>()
                .Where(r => r.On == CFRuneHost.Weapon && !weapon.Property.Contains(r.ID))
                .ToList();
            if (others.Count > 0)
                runes.Add(_random.Pick(others).ID);

            return proto + KindSeparator + "w:" + string.Join(',', runes);
        }

        if (TryComp(item, out CFArmorRunesComponent? armor) && (armor.Potency > 0 || armor.Resilient > 0))
            return proto + KindSeparator + "a:" + _random.Next(1, 4) + "," + (armor.Resilient > 0 ? 0 : 1);

        var alchemy = IsAlchemy(item);
        var potion = _tags.HasTag(item, PotionTag);
        var candidates = new List<string>();
        foreach (var other in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (other.Abstract
                || other.ID == proto
                || other.ID.Contains("Test")
                || !other.ID.StartsWith("CF")
                || !other.TryComp<CFItemComponent>(out _, Factory)
                || (alchemy
                    ? !other.TryComp<CFTraitComponent>(out var traits, Factory) || !traits.HasTrait(Alchemical)
                    : !IsMagicalPrototype(other) || IsPotionPrototype(other) != potion))
            {
                continue;
            }

            candidates.Add(other.ID);
        }

        return candidates.Count > 0 ? _random.Pick(candidates) : kind;
    }

    private bool IsMagicalPrototype(EntityPrototype proto)
    {
        if (proto.TryComp<CFTraitComponent>(out var traits, Factory) && traits.HasTrait(MagicalTrait))
            return true;

        return proto.TryComp<TagComponent>(out var tags, Factory) && _tags.HasTag(tags, MagicalTag);
    }

    private bool IsPotionPrototype(EntityPrototype proto)
    {
        return proto.TryComp<TagComponent>(out var tags, Factory) && _tags.HasTag(tags, PotionTag);
    }

    private static string ProtoOf(string kind)
    {
        var cut = kind.IndexOf(KindSeparator);
        return cut < 0 ? kind : kind[..cut];
    }

    /// <summary>A viewer-specific name for uncommon magic and mistaken identifications.</summary>
    public string? ApparentName(EntityUid examiner, EntityUid item)
    {
        if (!HasComp<CFCombatantComponent>(examiner) || !TryComp(item, out CFItemComponent? data)
            || !CanIdentify(item))
            return null;

        if (Believed(examiner, item) is { } believed)
            return ProtoOf(believed) == ProtoOf(KindOf(item)) ? null : NameOf(believed);

        if (data.Rarity == CFRarity.Common)
            return null;
        if (IsAlchemy(item))
            return Loc.GetString("cf-identify-name-alchemy");
        return Loc.GetString(_tags.HasTag(item, PotionTag) ? "cf-identify-name-potion" : "cf-identify-name-item");
    }

    private string NameOf(string kind)
    {
        return _prototypes.TryIndex<EntityPrototype>(ProtoOf(kind), out var proto) ? proto.Name : kind;
    }

    [SubscribeLocalEvent]
    private void OnDescription(Entity<CFItemComponent> ent, ref CFExamineDescriptionEvent args)
    {
        if (!HasComp<CFCombatantComponent>(args.Examiner) || !CanIdentify(ent))
            return;

        // Whatever it was identified as, that is what it reads as, even when it is wrong.
        if (Believed(args.Examiner, ent) is { } believed)
        {
            if (ProtoOf(believed) != ProtoOf(KindOf(ent))
                && _prototypes.TryIndex<EntityPrototype>(ProtoOf(believed), out var proto))
            {
                args.Description = proto.Description;
            }

            return;
        }

        // Common magic, such as a minor healing potion, is well known.
        if (ent.Comp.Rarity == CFRarity.Common)
            return;

        args.Description = IsAlchemy(ent) ? Loc.GetString("cf-identify-unknown-alchemy")
            : Loc.GetString(_tags.HasTag(ent, PotionTag) ? "cf-identify-unknown-potion" : "cf-identify-unknown-item");
    }

    /// <summary>
    /// After the description: that an item is unidentified, or what the character believes it does. Its healing and
    /// its runes are only shown once identified.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFItemComponent> ent, ref ExaminedEvent args)
    {
        if (!HasComp<CFCombatantComponent>(args.Examiner) || !CanIdentify(ent))
            return;

        using (args.PushGroup(nameof(CFIdentifySystem), 3))
        {
            if (Believed(args.Examiner, ent) is not { } believed)
            {
                args.PushMarkup(Loc.GetString(IsAlchemy(ent) ? "cf-identify-alchemy-unknown" : "cf-identify-examine-unknown"));
                return;
            }

            args.PushMarkup(Loc.GetString(IsAlchemy(ent) ? "cf-identify-alchemy-known" : "cf-identify-examine-known",
                ("name", NameOf(believed))));

            if (_prototypes.TryIndex<EntityPrototype>(ProtoOf(believed), out var proto)
                && proto.TryComp<CFHealConsumableComponent>(out var heal, Factory))
            {
                args.PushMarkup(Loc.GetString("cf-identify-examine-heal",
                    ("dice", heal.HealDice),
                    ("die", heal.HealDie),
                    ("bonus", heal.HealBonus == 0 ? string.Empty : heal.HealBonus.ToString("+0;-0"))));
            }

            if (TryComp(args.Examiner, out CFMagicKnowledgeComponent? knowledge)
                && knowledge.ExaminedForCurses.Contains(KindOf(ent)))
                args.PushMarkup(Loc.GetString(IsCursed(ent) ? "cf-identify-cursed" : "cf-identify-no-curse"));

            if (RunesText(believed) is { } runes)
                args.PushMarkup(Loc.GetString("cf-identify-examine-runes", ("runes", runes)));
        }
    }

    /// <summary>The runes a kind says the item carries, as "+1 striking flaming", or null for none.</summary>
    private string? RunesText(string kind)
    {
        var cut = kind.IndexOf(KindSeparator);
        if (cut < 0)
            return null;

        var parts = new List<string>();
        foreach (var section in kind[(cut + 1)..].Split(KindSeparator))
        {
            if (section.Length < 2)
                continue;

            var values = section[2..].Split(',');
            if (values.Length < 2 || !int.TryParse(values[0], out var potency) || !int.TryParse(values[1], out var second))
                continue;

            if (potency > 0)
                parts.Add(Loc.GetString("cf-identify-rune-potency", ("value", potency)));

            if (second > 0)
            {
                parts.Add(Loc.GetString(section[0] switch
                {
                    'w' => "cf-identify-rune-striking",
                    's' => "cf-identify-rune-reinforcing",
                    _ => "cf-identify-rune-resilient",
                }, ("grade", second)));
            }

            foreach (var id in values.Skip(2))
            {
                parts.Add(_prototypes.TryIndex<CFPropertyRunePrototype>(id, out var rune) ? rune.Name : id);
            }
        }

        return parts.Count > 0 ? string.Join(' ', parts) : null;
    }

    [SubscribeLocalEvent]
    private void OnGetExamineVerbs(Entity<CFItemComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !HasComp<CFCombatantComponent>(user) || Knows(user, ent))
            return;

        if (IsAlchemy(ent))
        {
            AddAlchemyVerb(user, ent, ref args);
            return;
        }

        var failed = TryComp(user, out CFMagicKnowledgeComponent? knowledge) && knowledge.Failed.Contains(KindOf(ent));
        var cost = ActionCost;
        if (TryComp(user, out CFCombatantComponent? combat) && TryComp(user, out CFAbilityScoreComponent? abilities)
            && TryBestSkill(user, combat, abilities, ent, out var skill, out _, out _))
            cost = IdentifyCost(user, skill);
        args.Verbs.Add(new ExamineVerb
        {
            Text = Loc.GetString("cf-identify-verb"),
            Message = failed ? Loc.GetString("cf-identify-failed-today")
                : Loc.GetString("cf-identify-verb-message", ("cost", cost)),
            Disabled = failed,
            Category = VerbCategory.Examine,
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/light.svg.192dpi.png")),
            Act = () => TryIdentify(user, ent),
        });
    }
}
