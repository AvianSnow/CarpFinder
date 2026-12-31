using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Party;
using Content.Shared.CF.Spells;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.CF.RollLog;

/// <summary>
/// The chat's Log: every roll and all damage with a player's side in it, worded for each player close enough to see it.
/// The systems that roll call it with the numbers they already have. It decides nothing about the rules.
/// </summary>
/// <remarks>
/// Attacks, damage, saves and checks against a creature go to everyone near. A check against a plain DC (a lock, a lie)
/// goes to the roller's party only. A check the rules keep secret is never logged: its caller says so.
/// A monster's AC, DCs and modifiers are not shown. A line says which passing bonus or penalty changed the result.
/// </remarks>
public sealed partial class CFRollLogSystem : EntitySystem
{
    private const string PlayerColor = "#8FC1E8";
    private const string OtherColor = "#E3A08F";
    private const string GoodColor = "#9BD58A";
    private const string BadColor = "#D98A7E";
    private const string CriticalColor = "#FFC440";
    private const string QuietColor = "#A7A7A7";

    /// <summary>Something that changed a result for the players, and against them. The paler two only did it together.</summary>
    private const string MatteredColor = "#7CE38B";
    private const string MatteredTogetherColor = "#CBE08A";
    private const string HurtColor = "#FF8A5C";
    private const string HurtTogetherColor = "#E8B98A";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFPartySystem _party = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFMonsterAttackSystem _monsterAttacks = default!;

    /// <summary>
    /// A list for the passing bonuses and penalties in a roll, or null when nobody would read them, so a fight between
    /// monsters does not pay for it.
    /// </summary>
    public List<CFRollFactor>? Collect(EntityUid user, EntityUid? target = null)
    {
        return Concerns(user, target) ? new List<CFRollFactor>() : null;
    }

    /// <summary>An attack roll. The weapon is null for a spell, whose casting has a line of its own.</summary>
    public void Attack(EntityUid user, EntityUid target, EntityUid? weapon, int d20, int modifier, int ac, CFDegree degree,
        List<CFRollFactor>? factors = null)
    {
        if (!Concerns(user, target))
            return;

        Send(target, viewer => Loc.GetString("cf-log-attack",
            ("user", Name(user, viewer)),
            ("target", Name(target, viewer)),
            ("weapon", weapon is { } item ? Part("cf-log-attack-weapon", "weapon", WeaponName(user, item, viewer)) : string.Empty),
            ("roll", Roll(user, d20, modifier)),
            ("dc", HidesNumbers(target) ? string.Empty : Loc.GetString("cf-log-vs-ac", ("dc", ac))),
            ("result", AttackResult(degree))) + Mattered(user, viewer, d20, modifier, ac, degree, factors, attack: true));
    }

    /// <summary>A save or a Perception check against something.</summary>
    public void Save(EntityUid uid, CFDefenseType defense, int d20, int modifier, int dc, CFDegree degree, EntityUid? source = null,
        List<CFRollFactor>? factors = null)
    {
        if (!Concerns(uid, source))
            return;

        Send(uid, viewer => Loc.GetString("cf-log-check",
            ("user", Name(uid, viewer)),
            ("check", Loc.GetString($"cf-log-defense-{defense.ToString().ToLowerInvariant()}")),
            ("target", string.Empty),
            ("roll", Roll(uid, d20, modifier)),
            ("dc", Dc(dc, source)),
            ("result", Result(degree))) + Mattered(uid, viewer, d20, modifier, dc, degree, factors));
    }

    /// <summary>A skill check. Against a creature everyone near reads it, against a plain DC only the roller's party.</summary>
    /// <param name="against">The creature a plain DC is from, when it is one's and the check is not made at it.</param>
    public void Skill(EntityUid user, string skill, int d20, int modifier, int dc, CFDegree degree, EntityUid? target = null,
        List<CFRollFactor>? factors = null, EntityUid? against = null)
    {
        if (!Concerns(user, target))
            return;

        Send(user, viewer => Loc.GetString("cf-log-check",
            ("user", Name(user, viewer)),
            ("check", SkillName(skill)),
            ("target", target is { } other && other != user ? Part("cf-log-check-target", "target", Name(other, viewer)) : string.Empty),
            ("roll", Roll(user, d20, modifier)),
            ("dc", Dc(dc, target ?? against)),
            ("result", Result(degree))) + Mattered(user, viewer, d20, modifier, dc, degree, factors),
            target == null ? user : null);
    }

    /// <summary>One skill check held against several creatures' DCs.</summary>
    public void GroupSkill(EntityUid user, string skill, int d20, int modifier, List<CFDegree> results)
    {
        if (results.Count == 0 || !Concerns(user, null))
            return;

        var beaten = 0;
        foreach (var degree in results)
        {
            if (degree.IsSuccess())
                beaten++;
        }

        Send(user, viewer => Loc.GetString("cf-log-group",
            ("user", Name(user, viewer)),
            ("check", SkillName(skill)),
            ("roll", Roll(user, d20, modifier)),
            ("beaten", Colored(beaten > 0 ? GoodColor : BadColor, beaten.ToString())),
            ("count", results.Count)),
            user);
    }

    /// <summary>
    /// Rolls a d20 against a DC and logs it, for a check that is neither an attack, a save nor a skill check of the
    /// shared kind. <paramref name="check"/> is the locale id of what it is called.
    /// </summary>
    /// <param name="against">The creature the DC is from, when it is one's.</param>
    public CFDegree RollCheck(EntityUid user, LocId check, int modifier, int dc, int? d20 = null, EntityUid? against = null)
    {
        var die = d20 ?? _random.Next(1, 21);
        var degree = CFDegrees.DegreeOfSuccess(die, modifier, dc);
        Check(user, check, die, modifier, dc, degree, against: against);
        return degree;
    }

    /// <inheritdoc cref="RollCheck"/>
    public void Check(EntityUid user, LocId check, int d20, int modifier, int dc, CFDegree degree, EntityUid? target = null,
        EntityUid? against = null)
    {
        if (!Concerns(user, target))
            return;

        Send(user, viewer => Loc.GetString("cf-log-check",
            ("user", Name(user, viewer)),
            ("check", Loc.GetString(check)),
            ("target", target is { } other ? Part("cf-log-check-target", "target", Name(other, viewer)) : string.Empty),
            ("roll", Roll(user, d20, modifier)),
            ("dc", Dc(dc, against)),
            ("result", Result(degree))));
    }

    /// <param name="rolled">What it was before resistances, shields and the like, shown when it differs.</param>
    public void Damage(EntityUid? source, EntityUid target, int amount, int rolled, string damageType, bool persistent = false)
    {
        if (!Concerns(target, source))
            return;

        var color = OtherColor;
        var type = damageType.ToLowerInvariant();
        if (CFDamageTypes.TryResolve(_prototypes, damageType, out var proto))
        {
            color = proto.Color.ToHexNoAlpha();
            type = Loc.GetString(proto.Name);
        }

        if (persistent)
            type = Loc.GetString("cf-log-persistent", ("type", type));

        Send(target, viewer => Loc.GetString("cf-log-damage",
            ("target", Name(target, viewer)),
            ("damage", Colored(color, Loc.GetString("cf-log-damage-amount", ("amount", amount), ("type", type)))),
            ("rolled", rolled != amount ? Colored(QuietColor, Loc.GetString("cf-log-damage-rolled", ("rolled", rolled))) : string.Empty),
            ("source", source is { } user && user != target && !TerminatingOrDeleted(user) ? Part("cf-log-source", "source", Name(user, viewer)) : string.Empty)));
    }

    public void Healed(EntityUid target, int amount, EntityUid healer)
    {
        if (amount <= 0 || !Concerns(target, healer))
            return;

        Send(target, viewer => Loc.GetString("cf-log-heal",
            ("target", Name(target, viewer)),
            ("amount", Colored(GoodColor, amount.ToString())),
            ("source", healer != target && !TerminatingOrDeleted(healer) ? Part("cf-log-source", "source", Name(healer, viewer)) : string.Empty)));
    }

    /// <summary>
    /// A spell is cast. Only a spell from the players' side is named: recognizing an enemy's takes a feat or a reaction.
    /// </summary>
    public void Cast(EntityUid caster, Entity<CFSpellComponent> spell)
    {
        if (!Concerns(caster, null))
            return;

        var name = FormattedMessage.EscapeText(MetaData(spell).EntityName);
        var known = _party.IsPlayerSide(_factions.Side(caster));
        Send(caster, viewer => known
            ? Loc.GetString("cf-log-cast", ("user", Name(caster, viewer)), ("spell", Colored(CriticalColor, name)))
            : Loc.GetString("cf-log-cast-unknown", ("user", Name(caster, viewer))));
    }

    public void Dying(EntityUid target, int value)
    {
        if (Concerns(target, null))
            Send(target, viewer => Loc.GetString("cf-log-dying", ("target", Name(target, viewer)), ("value", value)));
    }

    public void Died(EntityUid target, EntityUid? killer)
    {
        if (Concerns(target, killer))
            Send(target, viewer => Loc.GetString("cf-log-died", ("target", Name(target, viewer))));
    }

    /// <summary>Whether a player's side is in it. Monsters fighting each other are not logged.</summary>
    private bool Concerns(EntityUid a, EntityUid? b)
    {
        return _net.IsServer && (OfPlayers(a) || b is { } other && OfPlayers(other));
    }

    private bool OfPlayers(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && (HasComp<ActorComponent>(uid) || _party.IsPlayerSide(_factions.Side(uid)));
    }

    /// <summary>A monster keeps its numbers to itself: Recall Knowledge is how to learn them.</summary>
    private bool HidesNumbers(EntityUid? owner)
    {
        return owner is { } uid && HasComp<MobStateComponent>(uid) && !OfPlayers(uid);
    }

    private string Dc(int dc, EntityUid? owner)
    {
        return HidesNumbers(owner) ? string.Empty : Loc.GetString("cf-log-vs-dc", ("dc", dc));
    }

    /// <summary>A line under the roll for what helped, and one for what hurt, if either changed the result.</summary>
    private string Mattered(EntityUid roller, EntityUid? viewer, int d20, int modifier, int dc, CFDegree degree,
        List<CFRollFactor>? factors, bool attack = false)
    {
        // A result something else has moved, such as Juggernaut, is not the numbers' doing.
        if (factors == null || factors.Count == 0 || CFDegrees.DegreeOfSuccess(d20, modifier, dc) != degree)
            return string.Empty;

        return Swing(helping: true) + Swing(helping: false);

        string Swing(bool helping)
        {
            if (CFRollFactors.Judge(d20, modifier, dc, factors, helping, attack) is not { } swing)
                return string.Empty;

            // Green is good for the players, whoever rolled: a monster's save failing because it is frightened is.
            var good = helping == OfPlayers(roller);
            var together = swing.Needed.Count == 0;
            var id = together ? "cf-log-mattered-together" : swing.Helped.Count > 0 ? "cf-log-mattered-with" : "cf-log-mattered";
            var line = Loc.GetString(id,
                ("factors", Listed(together ? swing.Helped : swing.Needed, viewer, attack)),
                ("helped", Listed(swing.Helped, viewer, attack)),
                ("from", ResultNoun(swing.From, attack)),
                ("to", ResultNoun(degree, attack)));
            var color = good
                ? together ? MatteredTogetherColor : MatteredColor
                : together ? HurtTogetherColor : HurtColor;
            return "\n    " + Colored(color, line);
        }
    }

    private string Listed(List<CFRollFactor> factors, EntityUid? viewer, bool attack)
    {
        var text = string.Empty;
        for (var i = 0; i < factors.Count; i++)
        {
            if (i > 0)
                text += i == factors.Count - 1 ? Loc.GetString("cf-log-factor-and") : ", ";

            text += FactorText(factors[i], viewer, attack);
        }

        return text;
    }

    private string FactorText(CFRollFactor factor, EntityUid? viewer, bool attack)
    {
        var label = FormattedMessage.EscapeText(factor.Label);
        if (factor.By is { } by && !TerminatingOrDeleted(by))
        {
            // An enemy's spell keeps its name here too.
            label = OfPlayers(by)
                ? Loc.GetString("cf-log-factor-by", ("name", FormattedMessage.EscapeText(Identity.Name(by, EntityManager, viewer))), ("factor", label))
                : Loc.GetString("cf-factor-enemy");
        }

        var value = (factor.Value > 0 ? "+" : string.Empty) + factor.Value;
        var on = !factor.OnDc ? string.Empty : attack ? " AC" : " DC";
        return $"[bold]{label}[/bold] ({value}{on})";
    }

    private string ResultNoun(CFDegree degree, bool attack)
    {
        var name = degree switch
        {
            CFDegree.CriticalSuccess => attack ? "critical-hit" : "critical-success",
            CFDegree.Success => attack ? "hit" : "success",
            CFDegree.CriticalFailure => attack ? "critical-miss" : "critical-failure",
            _ => attack ? "miss" : "failure",
        };
        return Loc.GetString($"cf-log-a-{name}");
    }

    /// <param name="partyOf">When set, only this creature and its party are told.</param>
    private void Send(EntityUid where, Func<EntityUid?, string> line, EntityUid? partyOf = null)
    {
        foreach (var session in Filter.Pvs(where, entityManager: EntityManager).Recipients)
        {
            var viewer = session.AttachedEntity;
            if (partyOf is { } roller && (viewer is not { } mob || !_party.SameParty(mob, roller)))
                continue;

            RaiseNetworkEvent(new CFRollLogEvent(line(viewer)), session);
        }
    }

    private string Name(EntityUid uid, EntityUid? viewer)
    {
        // A creature nobody has found keeps its name to itself.
        if (viewer is { } observer
            && observer != uid
            && HasComp<CFCombatantComponent>(observer)
            && !_party.SameParty(observer, uid)
            && _stealth.Detection(uid, observer) == CFDetection.Undetected)
        {
            return Colored(OtherColor, Loc.GetString("cf-log-unseen"));
        }

        var name = FormattedMessage.EscapeText(Identity.Name(uid, EntityManager, viewer));
        return Colored(_party.IsPlayerSide(_factions.Side(uid)) ? PlayerColor : OtherColor, name);
    }

    private string WeaponName(EntityUid user, EntityUid weapon, EntityUid? viewer)
    {
        if (weapon != user && !TerminatingOrDeleted(weapon))
            return FormattedMessage.EscapeText(Identity.Name(weapon, EntityManager, viewer));

        return _monsterAttacks.TryCurrent(user, out var attack) ? FormattedMessage.EscapeText(attack.Name) : string.Empty;
    }

    private string SkillName(string skill)
    {
        return _prototypes.TryIndex<CFAbilitySkillPrototype>(skill, out var proto)
            ? Loc.GetString(proto.Name)
            : Loc.TryGetString($"cf-log-skill-{skill.ToLowerInvariant()}", out var name) ? name : skill;
    }

    /// <summary>An optional part of a line, or nothing.</summary>
    private string Part(string id, string argument, string value)
    {
        return value.Length == 0 ? string.Empty : Loc.GetString(id, (argument, value));
    }

    private string Roll(EntityUid roller, int d20, int modifier)
    {
        // A flat check is only its die, and of a monster's roll only the total is told, or its modifier could be read off.
        if (modifier == 0 || HidesNumbers(roller))
            return (d20 + modifier).ToString();

        var sign = modifier < 0 ? "-" : "+";
        return $"{d20} {sign} {Math.Abs(modifier)} = {d20 + modifier}";
    }

    private static string Colored(string color, string text)
    {
        return $"[color={color}]{text}[/color]";
    }

    private string AttackResult(CFDegree degree)
    {
        return degree switch
        {
            CFDegree.CriticalSuccess => Colored(CriticalColor, Loc.GetString("cf-log-critical-hit")),
            CFDegree.Success => Colored(GoodColor, Loc.GetString("cf-log-hit")),
            CFDegree.CriticalFailure => Colored(BadColor, Loc.GetString("cf-log-critical-miss")),
            _ => Colored(BadColor, Loc.GetString("cf-log-miss")),
        };
    }

    private string Result(CFDegree degree)
    {
        return degree switch
        {
            CFDegree.CriticalSuccess => Colored(CriticalColor, Loc.GetString("cf-log-critical-success")),
            CFDegree.Success => Colored(GoodColor, Loc.GetString("cf-log-success")),
            CFDegree.CriticalFailure => Colored(BadColor, Loc.GetString("cf-log-critical-failure")),
            _ => Colored(BadColor, Loc.GetString("cf-log-failure")),
        };
    }
}
