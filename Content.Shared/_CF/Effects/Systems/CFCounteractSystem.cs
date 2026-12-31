using Content.Shared.CF.Classes;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>The spells still working on a creature, so a counteract has something to aim at.</summary>
[RegisterComponent]
public sealed partial class CFLingeringSpellsComponent : Component
{
    [ViewVariables]
    public List<CFLingeringSpell> Spells = new();
}

/// <summary>One spell cast on a creature: who cast it, how strong it was, and what to undo if it is counteracted.</summary>
public sealed class CFLingeringSpell
{
    /// <summary>What its bonuses are filed under in <see cref="CFBonusSystem"/>.</summary>
    public string Key = "";
    public string Name = "";

    /// <summary>The spell's id, so ending this also ends the spell if its caster is sustaining it.</summary>
    public string Spell = "";
    public EntityUid Caster;
    public int Rank;
    public int Dc;
    public TimeSpan Expires;
    public bool Bonuses;
    public HashSet<CFConditionKind> Conditions = new();
}

/// <summary>
/// Raised on a creature when a counteract has ended one of the spells on it, after what the spell left there is gone.
/// An emanation its caster carries ends with it (<see cref="CFAuraSystem"/>).
/// </summary>
[ByRefEvent]
public readonly record struct CFSpellDispelledEvent(string Key);

/// <summary>
/// PF2e counteracting. A counteract check is the caster's spell attack modifier against the effect's DC, and the degree
/// decides how high a rank it can end: four ranks above on a critical success, one above on a success, and only a lower
/// rank on a failure. Only spells cast through a spell action are remembered, and only their bonuses and the conditions
/// <see cref="CFConditionSystem.EndCondition"/> can end.
/// </summary>
public sealed partial class CFCounteractSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFSpellSystem _spells = default!;

    /// <summary>
    /// Remembers that a spell has put something lasting on <paramref name="target"/>. Returns the key its bonuses go under,
    /// or null when the source is not a spell.
    /// </summary>
    public string? Note(CFEffectArgs args, EntityUid target, float seconds, CFConditionKind? condition = null, bool bonus = false)
    {
        if (!TryComp(args.Source, out CFSpellComponent? spell))
            return null;

        var now = _timing.CurTime;
        var comp = EnsureComp<CFLingeringSpellsComponent>(target);
        comp.Spells.RemoveAll(old => old.Expires <= now);

        var key = Key(spell.Spell.Id, args.User);
        var entry = comp.Spells.Find(old => old.Key == key);
        if (entry == null)
        {
            entry = new CFLingeringSpell
            {
                Key = key,
                Name = _prototypes.TryIndex(spell.Spell, out var proto) ? proto.Name : spell.Spell.Id,
                Spell = spell.Spell.Id,
                Caster = args.User,
            };
            comp.Spells.Add(entry);
        }

        entry.Rank = Math.Max(1, args.Rank);
        entry.Dc = args.Dc;
        var expires = now + TimeSpan.FromSeconds(Math.Max(1f, seconds));
        if (expires > entry.Expires)
            entry.Expires = expires;

        entry.Bonuses |= bonus;
        if (condition is { } kind)
            entry.Conditions.Add(kind);

        return key;
    }

    /// <summary>What everything one caster's spell leaves on creatures is filed under.</summary>
    public static string Key(string spell, EntityUid caster)
    {
        return $"spell:{spell}:{caster}";
    }

    /// <summary>The key for a spell action and its caster. Null when the source is not a spell.</summary>
    public string? KeyOf(EntityUid source, EntityUid caster)
    {
        return TryComp(source, out CFSpellComponent? spell) ? Key(spell.Spell.Id, caster) : null;
    }

    /// <summary>
    /// Ends what one spell left on <paramref name="target"/>, with no check: its bonuses and the conditions it gave. For
    /// a spell that only works in a place the creature has now left.
    /// </summary>
    public void EndFrom(EntityUid target, string key)
    {
        if (TryComp(target, out CFLingeringSpellsComponent? comp) && comp.Spells.Find(old => old.Key == key) is { } spell)
            End(target, comp, spell);
    }

    /// <summary>Whether a counteract check of this degree ends an effect of <paramref name="targetRank"/>.</summary>
    public static bool Counteracts(CFDegree degree, int counteractRank, int targetRank)
    {
        return degree switch
        {
            CFDegree.CriticalSuccess => targetRank <= counteractRank + 3,
            CFDegree.Success => targetRank <= counteractRank + 1,
            CFDegree.Failure => targetRank < counteractRank,
            _ => false,
        };
    }

    /// <summary>
    /// Tries to counteract one spell on <paramref name="target"/>: one cast by the dispeller's enemies first, then the
    /// highest rank. False when there was nothing to aim at.
    /// </summary>
    public bool TryDispel(EntityUid dispeller, EntityUid target, int counteractRank, int modifier, int? d20 = null)
    {
        if (TryDispelLingering(dispeller, target, counteractRank, modifier, d20))
            return true;

        return TryDispelSustained(dispeller, target, counteractRank, modifier, d20) || TryDispelSummoned(dispeller, target, counteractRank, modifier, d20);
    }

    /// <summary>
    /// A sustained spell the target is keeping going. It is the only way to end one early: the highest rank is aimed at.
    /// </summary>
    private bool TryDispelSustained(EntityUid dispeller, EntityUid target, int counteractRank, int modifier, int? d20)
    {
        if (!TryComp(target, out CFSustainedCastsComponent? casts) || casts.Casts.Count == 0)
            return false;

        var aim = casts.Casts[0];
        foreach (var cast in casts.Casts)
        {
            if (cast.Rank > aim.Rank)
                aim = cast;
        }

        var degree = _rolls.RollCheck(dispeller, "cf-log-counteract", modifier, aim.Dc, d20, target);
        if (!Counteracts(degree, counteractRank, aim.Rank))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-dispel-failed", ("spell", aim.Name)), target);
            return true;
        }

        _spells.EndSustained(target, aim);
        _popup.PopupEntity(Loc.GetString("cf-spell-dispelled", ("spell", aim.Name)), target);
        return true;
    }

    /// <summary>A creature a summoning spell called is itself the spell: a dispel sends it back.</summary>
    private bool TryDispelSummoned(EntityUid dispeller, EntityUid target, int counteractRank, int modifier, int? d20)
    {
        if (!TryComp(target, out CFSummonedComponent? summoned) || !summoned.FromSpell)
            return false;

        var name = MetaData(target).EntityName;
        var degree = _rolls.RollCheck(dispeller, "cf-log-counteract", modifier, summoned.Dc, d20, target);
        if (!Counteracts(degree, counteractRank, Math.Max(1, summoned.Rank)))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-dispel-failed", ("spell", name)), target);
            return true;
        }

        _popup.PopupEntity(Loc.GetString("cf-spell-dispelled", ("spell", name)), target);
        var request = new CFUnsummonRequestEvent(target);
        RaiseLocalEvent(ref request);
        return true;
    }

    private bool TryDispelLingering(EntityUid dispeller, EntityUid target, int counteractRank, int modifier, int? d20)
    {
        if (!TryComp(target, out CFLingeringSpellsComponent? comp))
            return false;

        var now = _timing.CurTime;
        comp.Spells.RemoveAll(old => old.Expires <= now);
        CFLingeringSpell? aim = null;
        foreach (var entry in comp.Spells)
        {
            if (aim == null || Better(dispeller, entry, aim))
                aim = entry;
        }

        if (aim == null)
            return false;

        var degree = _rolls.RollCheck(dispeller, "cf-log-counteract", modifier, aim.Dc, d20, aim.Caster);
        if (!Counteracts(degree, counteractRank, aim.Rank))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-dispel-failed", ("spell", aim.Name)), target);
            return true;
        }

        // What a sustained spell left on the target goes, and so does the spell itself, or it would only come back.
        if (TryComp(aim.Caster, out CFSustainedCastsComponent? running)
            && running.Casts.Find(cast => cast.Spell.Id == aim.Spell) is { } sustained)
        {
            _spells.EndSustained(aim.Caster, sustained);
        }

        End(target, comp, aim);
        _popup.PopupEntity(Loc.GetString("cf-spell-dispelled", ("spell", aim.Name)), target);
        var dispelled = new CFSpellDispelledEvent(aim.Key);
        RaiseLocalEvent(target, ref dispelled);
        return true;
    }

    private bool Better(EntityUid dispeller, CFLingeringSpell candidate, CFLingeringSpell current)
    {
        var candidateHostile = _factions.CanHarm(dispeller, candidate.Caster);
        var currentHostile = _factions.CanHarm(dispeller, current.Caster);
        if (candidateHostile != currentHostile)
            return candidateHostile;

        return candidate.Rank > current.Rank;
    }

    private void End(EntityUid target, CFLingeringSpellsComponent comp, CFLingeringSpell spell)
    {
        if (spell.Bonuses)
            _bonuses.RemoveBonusesFrom(target, spell.Key);

        foreach (var kind in spell.Conditions)
        {
            _conditions.EndCondition(target, kind);
        }

        comp.Spells.Remove(spell);
    }
}
