using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

/// <summary>An Animist's attuned apparitions. The first vessel is the primary apparition's. An empty id is an apparition with no vessel yet.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFApparitionsComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<string> Vessels = new();

    /// <summary>Apparition slots per rank, indexed as a spellbook's slots are. They are spent like a spontaneous caster's.</summary>
    [DataField, AutoNetworkedField]
    public List<int> ApparitionSlots = new();

    /// <summary>Apparition slots used per rank.</summary>
    [DataField, AutoNetworkedField]
    public List<int> ApparitionExpended = new();

    /// <summary>The spells apparition slots can cast.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<CFSpellPrototype>> ApparitionSpells = new();
}

/// <summary>An action that makes another attuned apparition the primary one (Circle of Spirits).</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFCircleOfSpiritsActionComponent : Component
{
}

/// <summary>A body lent by a vessel spell: a natural attack that lasts until the spell lapses. Holds what to put back.</summary>
[RegisterComponent]
public sealed partial class CFFormAttackComponent : Component
{
    [DataField]
    public TimeSpan Expires;

    [DataField]
    public int OldDice;

    [DataField]
    public int OldDie;

    [DataField]
    public string OldType = string.Empty;

    [DataField]
    public bool OldFinesse;

    [DataField]
    public bool OldAgile;

    [DataField]
    public bool OldTrip;

    [DataField]
    public bool OldDisarm;
}

/// <summary>Gives the target a natural attack for a while, such as Devouring Dark Form's tentacle.</summary>
public sealed partial class CFFormAttackEffect : CFEffect
{
    [DataField]
    public int Dice = 1;

    [DataField]
    public int Die = 6;

    [DataField(required: true)]
    public string DamageType = string.Empty;

    [DataField]
    public bool Finesse;

    [DataField]
    public bool Agile;

    [DataField]
    public float DurationSeconds = 12f;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFApparitionSystem>().StartForm(target, this);
    }
}

/// <summary>
/// Trains the target in some skills for a while (Traveling Workshop). The rank grows with the spell's rank: trained, expert
/// from <see cref="ExpertRank"/>, master from <see cref="MasterRank"/>. A rank the creature already beats changes nothing.
/// </summary>
public sealed partial class CFTemporarySkillEffect : CFEffect
{
    [DataField(required: true)]
    public List<string> Skills = new();

    [DataField]
    public int ExpertRank = 3;

    [DataField]
    public int MasterRank = 5;

    [DataField]
    public float DurationSeconds = 60f;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var target = args.Target ?? args.User;
        if (!entities.TryGetComponent(target, out CFCombatantComponent? combat))
            return;

        var rank = args.Rank >= MasterRank ? CFProficiencyRank.Master
            : args.Rank >= ExpertRank ? CFProficiencyRank.Expert
            : CFProficiencyRank.Trained;
        var expires = entities.System<CFApparitionSystem>().Now + TimeSpan.FromSeconds(DurationSeconds);
        foreach (var skill in Skills)
        {
            combat.TemporarySkills.RemoveAll(lent => !lent.FromTome && lent.Skill == skill);
            combat.TemporarySkills.Add(new CFTemporarySkill { Skill = skill, Rank = rank, Expires = expires });
        }

        entities.Dirty(target, combat);
    }
}

/// <summary>Gives back the target's reaction (Store Time).</summary>
public sealed partial class CFRestoreReactionEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target || !entities.TryGetComponent(target, out CFCombatOptionsComponent? options))
            return;

        options.ReactionSpent = 0;
        entities.Dirty(target, options);
    }
}

/// <summary>The rules for apparition spell slots, which are separate from an Animist's prepared ones.</summary>
public static class CFApparitions
{
    /// <summary>
    /// True when casting this spell spends an apparition slot. A spell the Animist also has a prepared charge of uses the charge first.
    /// </summary>
    public static bool UsesSlot(CFApparitionsComponent? book, CFCastingEntry? prepared, ProtoId<CFSpellPrototype> spell, int rank)
    {
        return rank > 0
            && book != null
            && book.ApparitionSpells.Contains(spell)
            && !(prepared is { Prepared: true } && CFPreparedSpells.Charges(prepared, spell).Ready > 0);
    }

    public static int Total(CFApparitionsComponent book, int rank)
    {
        return rank >= 0 && rank < book.ApparitionSlots.Count ? book.ApparitionSlots[rank] : 0;
    }

    public static int Left(CFApparitionsComponent book, int rank)
    {
        var spent = rank >= 0 && rank < book.ApparitionExpended.Count ? book.ApparitionExpended[rank] : 0;
        return Math.Max(0, Total(book, rank) - spent);
    }

    public static void Spend(CFApparitionsComponent book, int rank)
    {
        while (book.ApparitionExpended.Count <= rank)
        {
            book.ApparitionExpended.Add(0);
        }

        book.ApparitionExpended[rank]++;
    }

    public static void AddSlots(CFApparitionsComponent book, int rank, int count)
    {
        while (book.ApparitionSlots.Count <= rank)
        {
            book.ApparitionSlots.Add(0);
        }

        book.ApparitionSlots[rank] += count;
    }
}

public enum CFSustainState : byte
{
    /// <summary>Not running, so casting starts it and pays for it.</summary>
    None,

    /// <summary>Running. It keeps itself going, so casting it again does nothing.</summary>
    Running,
}

/// <summary>
/// A sustained spell. It keeps itself going with no input: <see cref="CFSpellSystem"/> runs its effects again every
/// <see cref="Pulse"/> for <see cref="Longest"/>. Only Dispel Magic ends one sooner. This is CarpFinder's rule: the rules
/// have the caster spend an action each round.
/// </summary>
public static class CFSustain
{
    public static readonly TimeSpan Pulse = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    public static CFSustainState State(CFSustainedSpellsComponent book, ProtoId<CFSpellPrototype> spell, TimeSpan now)
    {
        var index = book.Sustaining.FindIndex(entry => entry.Spell == spell);
        if (index < 0 || now - book.Sustaining[index].Started >= Longest)
            return CFSustainState.None;

        return CFSustainState.Running;
    }

    /// <summary>Starts the spell, replacing a run of it that has finished.</summary>
    public static void Start(CFSustainedSpellsComponent book, ProtoId<CFSpellPrototype> spell, TimeSpan now)
    {
        book.Sustaining.RemoveAll(entry => entry.Spell == spell);
        book.Sustaining.Add(new CFSustainedSpell(spell, now, now));
    }

    /// <summary>Ends the spell, as a dispel does.</summary>
    public static void End(CFSustainedSpellsComponent book, ProtoId<CFSpellPrototype> spell)
    {
        book.Sustaining.RemoveAll(entry => entry.Spell == spell);
    }
}

/// <summary>One sustained spell a creature has running: what to run again, where, and what a dispel has to beat.</summary>
public sealed class CFSustainedCast
{
    public EntityUid Action;
    public ProtoId<CFSpellPrototype> Spell;
    public string Name = "";

    /// <summary>Where it was aimed. Null for a spell on the caster, and unused by an emanation, which follows the caster.</summary>
    public Robust.Shared.Map.MapCoordinates? Aim;

    /// <summary>The one creature it was cast on, if it is that kind of spell.</summary>
    public EntityUid? Target;

    public TimeSpan Next;
    public TimeSpan Ends;
    public int Rank;
    public int Dc;

    /// <summary>How many times it has run again since it was cast.</summary>
    public int Pulses;
}

/// <summary>The sustained spells a creature has running. See <see cref="CFSustain"/>.</summary>
[RegisterComponent]
public sealed partial class CFSustainedCastsComponent : Component
{
    [ViewVariables]
    public List<CFSustainedCast> Casts = new();
}

/// <summary>Attuning to apparitions, changing the primary one, and the bodies vessel spells lend.</summary>
public sealed partial class CFApparitionSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;

    public TimeSpan Now => _timing.CurTime;

    /// <summary>
    /// Adds an apparition's spells to the repertoire. The primary apparition's vessel spell is granted now, and a Focus Point with it.
    /// Any other apparition's waits until it becomes the primary one.
    /// </summary>
    public void Attune(EntityUid mob, List<ProtoId<CFSpellPrototype>> spells, ProtoId<CFSpellPrototype>? vessel, bool primary)
    {
        EnsureComp<CFSpellbookComponent>(mob);
        var apparitions = EnsureComp<CFApparitionsComponent>(mob);
        foreach (var spell in spells)
        {
            if (!apparitions.ApparitionSpells.Contains(spell))
                apparitions.ApparitionSpells.Add(spell);

            _features.GrantSpell(mob, spell);
        }

        var id = vessel?.Id ?? string.Empty;
        if (primary)
        {
            apparitions.Vessels.Insert(0, id);
            if (vessel is { } primaryVessel)
                _features.GrantFocusSpell(mob, primaryVessel);
        }
        else
        {
            apparitions.Vessels.Add(id);
        }

        Dirty(mob, apparitions);
    }

    public void AddSlots(EntityUid mob, int rank, int count)
    {
        var apparitions = EnsureComp<CFApparitionsComponent>(mob);
        CFApparitions.AddSlots(apparitions, rank, count);
        Dirty(mob, apparitions);
    }

    /// <summary>Makes the next attuned apparition the primary one, swapping which vessel spell the character has.</summary>
    public bool ChangePrimary(EntityUid mob)
    {
        if (!TryComp(mob, out CFApparitionsComponent? apparitions) || apparitions.Vessels.Count < 2)
            return false;

        var old = apparitions.Vessels[0];
        var next = apparitions.Vessels[1];
        apparitions.Vessels[0] = next;
        apparitions.Vessels[1] = old;
        Dirty(mob, apparitions);

        if (old.Length > 0)
            RemoveSpell(mob, "CF" + old);

        if (next.Length > 0)
            _features.GrantSpell(mob, next);

        return true;
    }

    private void RemoveSpell(EntityUid mob, string action)
    {
        EntityUid? found = null;
        foreach (var existing in _actions.GetActions(mob))
        {
            if (MetaData(existing).EntityPrototype?.ID == action)
                found = existing;
        }

        if (found != null)
            _actions.RemoveAction(mob, found);
    }

    [SubscribeLocalEvent]
    private void OnCircle(Entity<CFCircleOfSpiritsActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;

        // Not handled means the action costs nothing, which is right for one that could not be used.
        if (!TryComp(args.Performer, out CFApparitionsComponent? apparitions) || apparitions.Vessels.Count < 2)
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("cf-apparition-only-one"), args.Performer, args.Performer);

            return;
        }

        args.Handled = true;
        if (!_net.IsServer)
            return;

        ChangePrimary(args.Performer);
        _popup.PopupEntity(Loc.GetString("cf-apparition-changed"), args.Performer, args.Performer);
    }

    public void StartForm(EntityUid target, CFFormAttackEffect form)
    {
        if (!_net.IsServer || !TryComp(target, out CFCombatOptionsComponent? options))
            return;

        // A second cast only renews the time, or the "old" attack would become the form's own.
        if (!TryComp(target, out CFFormAttackComponent? held))
        {
            held = AddComp<CFFormAttackComponent>(target);
            held.OldDice = options.NaturalDice;
            held.OldDie = options.NaturalDie;
            held.OldType = options.NaturalType;
            held.OldFinesse = options.NaturalFinesse;
            held.OldAgile = options.NaturalAgile;
            held.OldTrip = options.NaturalTrip;
            held.OldDisarm = options.NaturalDisarm;
        }

        held.Expires = _timing.CurTime + TimeSpan.FromSeconds(form.DurationSeconds);
        options.NaturalDice = form.Dice;
        options.NaturalDie = form.Die;
        options.NaturalType = form.DamageType;
        options.NaturalFinesse = form.Finesse;
        options.NaturalAgile = form.Agile;
        options.NaturalTrip = false;
        options.NaturalDisarm = false;
        Dirty(target, options);
    }

    public void EndForm(EntityUid uid)
    {
        if (!TryComp(uid, out CFFormAttackComponent? held))
            return;

        if (TryComp(uid, out CFCombatOptionsComponent? options))
        {
            options.NaturalDice = held.OldDice;
            options.NaturalDie = held.OldDie;
            options.NaturalType = held.OldType;
            options.NaturalFinesse = held.OldFinesse;
            options.NaturalAgile = held.OldAgile;
            options.NaturalTrip = held.OldTrip;
            options.NaturalDisarm = held.OldDisarm;
            Dirty(uid, options);
        }

        RemComp<CFFormAttackComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var lent = EntityQueryEnumerator<CFCombatantComponent>();
        while (lent.MoveNext(out var uid, out var combat))
        {
            if (combat.TemporarySkills.Count > 0 && combat.TemporarySkills.RemoveAll(skill => !skill.FromTome && now >= skill.Expires) > 0)
                Dirty(uid, combat);
        }

        var query = EntityQueryEnumerator<CFFormAttackComponent>();
        while (query.MoveNext(out var uid, out var held))
        {
            if (now >= held.Expires)
                EndForm(uid);
        }
    }
}
