using Content.Shared.CF.Classes;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;
using Content.Shared.CF.Actions;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Spells;

/// <summary>
/// Casts spells from the radial wheel and hotbar. It pays for the cast (spell slot, volley bookkeeping),
/// then hands the action to <see cref="CFEffectSystem"/>, which resolves targets, checks, and effects.
/// </summary>
public sealed partial class CFSpellSystem : EntitySystem
{
    [Dependency] private CFActivitySystem _activities = default!;
    [Dependency] private CFWaterSystem _water = default!;
    [Dependency] private CFPsiSystem _psi = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private Content.Shared.CF.RollLog.CFRollLogSystem _rolls = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actionDelays = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFStrikeSystem _strikes = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSpellshapeSystem _spellshapes = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFReactionSystem _reactions = default!;
    [Dependency] private CFBloodMagicSystem _blood = default!;
    [Dependency] private CFAnimistSystem _animist = default!;
    [Dependency] private Robust.Shared.Prototypes.IPrototypeManager _prototypes = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private CFWitchSystem _witch = default!;
    [Dependency] private Content.Shared.CF.Items.CFSpellItemSystem _spellItems = default!;

    [SubscribeLocalEvent]
    private void OnInstant(Entity<CFSpellComponent> spell, ref CFSpellCastInstantEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer || !TrySpendCast(args.Performer, spell))
            return;

        _psi.NoteCast(args.Performer, spell);

        // An emanation (bless) centers on the caster. Anything else affects the caster.
        if (HasComp<CFAreaEffectComponent>(spell))
            _effects.ResolveArea(spell, args.Performer, _transform.GetMapCoordinates(args.Performer));
        else
            _effects.ResolveTarget(spell, args.Performer, args.Performer);

        KeepGoing(args.Performer, spell, null);
        FinishCast(args.Performer);
    }

    [SubscribeLocalEvent]
    private void OnTarget(Entity<CFSpellComponent> spell, ref CFSpellCastTargetEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp(spell, out CFModeChoiceComponent? mode) && mode.Chosen != 0)
        {
            CastMode(spell, mode, ref args);
            return;
        }

        if (TryComp(spell, out CFProjectileDeliveryComponent? bolts) && bolts.IsVolley)
        {
            CastVolleyShot(spell, bolts, ref args);
            return;
        }

        // A target the spell refuses costs nothing: the server leaves the cast unhandled, so no action is spent.
        if (_net.IsServer && !CanCastAt(spell, args.Performer, args.Target))
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        if (!TrySpendCast(args.Performer, spell))
            return;

        _psi.NoteCast(args.Performer, spell);
        _effects.DeliverToTarget(spell, args.Performer, args.Target);
        KeepGoing(args.Performer, spell, null, args.Target);
        FinishCast(args.Performer, HasComp<CFMessageSpellComponent>(spell));
    }

    [SubscribeLocalEvent]
    private void OnArea(Entity<CFSpellComponent> spell, ref CFSpellCastAreaEvent args)
    {
        if (args.Handled)
            return;

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var aim = _transform.ToMapCoordinates(args.Target);
        if (!_effects.ValidateArea(spell, args.Performer, aim, out var failure))
        {
            if (failure != null)
                _popup.PopupEntity(Loc.GetString(failure), args.Performer, args.Performer);
            return;
        }

        args.Handled = true;
        if (TryMoveSustained(args.Performer, spell, aim))
            return;

        if (!TrySpendCast(args.Performer, spell))
            return;

        _psi.NoteCast(args.Performer, spell);
        _effects.ResolveArea(spell, args.Performer, aim);
        KeepGoing(args.Performer, spell, aim);
        FinishCast(args.Performer);
    }

    /// <summary>
    /// Casting a running spell again that can be moved: it goes to the new spot and nothing is paid. The damage there comes
    /// with its next pulse, so moving it over and over does not burn anything more often.
    /// </summary>
    private bool TryMoveSustained(EntityUid caster, Entity<CFSpellComponent> spell, MapCoordinates aim)
    {
        if (!spell.Comp.Sustained
            || !spell.Comp.MovesWhenRecast
            || !TryComp(caster, out CFSustainedCastsComponent? casts)
            || casts.Casts.Find(cast => cast.Spell == spell.Comp.Spell) is not { } running)
        {
            return false;
        }

        running.Aim = aim;
        _popup.PopupEntity(Loc.GetString("cf-spell-sustain-moved", ("spell", running.Name)), caster, caster);
        return true;
    }

    /// <summary>The creature has this sustained spell running. The spellbook's copy is what a client sees.</summary>
    public bool IsSustaining(EntityUid caster, ProtoId<CFSpellPrototype> spell)
    {
        if (TryComp(caster, out CFSustainedSpellsComponent? running))
            return CFSustain.State(running, spell, _timing.CurTime) == CFSustainState.Running;

        return TryComp(caster, out CFSustainedCastsComponent? casts) && casts.Casts.Exists(cast => cast.Spell == spell);
    }

    /// <summary>A sustained spell has been cast: from now on it runs again by itself. See <see cref="CFSustain"/>.</summary>
    private void KeepGoing(EntityUid caster, Entity<CFSpellComponent> spell, MapCoordinates? aim, EntityUid? target = null)
    {
        if (!spell.Comp.Sustained)
            return;

        var now = _timing.CurTime;
        var running = EnsureComp<CFSustainedSpellsComponent>(caster);
        CFSustain.Start(running, spell.Comp.Spell, now);
        Dirty(caster, running);

        var level = CompOrNull<CFCombatantComponent>(caster)?.Level ?? 1;
        var casts = EnsureComp<CFSustainedCastsComponent>(caster);
        casts.Casts.RemoveAll(old => old.Spell == spell.Comp.Spell);
        casts.Casts.Add(new CFSustainedCast
        {
            Action = spell,
            Spell = spell.Comp.Spell,
            Name = MetaData(spell).EntityName,
            Aim = aim,
            Target = target,
            Next = now + CFSustain.Pulse,
            Ends = now + (spell.Comp.SustainSeconds > 0f ? TimeSpan.FromSeconds(spell.Comp.SustainSeconds) : CFSustain.Longest),
            Rank = spell.Comp.Focus || spell.Comp.Rank == 0 ? CFCasting.CantripRank(level) : Math.Max(1, spell.Comp.ResolvedRank),
            Dc = CFCasting.Spellcasting(
                _prototypes,
                CompOrNull<CFCombatantComponent>(caster),
                CompOrNull<CFAbilityScoreComponent>(caster),
                CFCastingEntries.For(EntityManager, caster, spell.Comp.Entry)).Dc,
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFSustainedCastsComponent>();
        while (query.MoveNext(out var caster, out var casts))
        {
            for (var i = casts.Casts.Count - 1; i >= 0; i--)
            {
                var cast = casts.Casts[i];
                if (now >= cast.Ends || TerminatingOrDeleted(cast.Action) || !_mobState.IsAlive(caster))
                {
                    casts.Casts.RemoveAt(i);
                    continue;
                }

                if (now < cast.Next)
                    continue;

                cast.Next = now + CFSustain.Pulse;
                cast.Pulses++;
                Pulse(caster, cast);
            }

            if (casts.Casts.Count == 0)
                RemCompDeferred<CFSustainedCastsComponent>(caster);
        }
    }

    /// <summary>Runs a sustained spell's effects again, for nothing: on the caster, around the caster, or where it was aimed.</summary>
    private void Pulse(EntityUid caster, CFSustainedCast cast)
    {
        // The hand is moved by the caster. A pulse must not select the item again.
        if (HasComp<CFTelekineticHandComponent>(cast.Action))
            return;

        if (cast.Target is { } target)
        {
            // A spell on one creature tries it again, for as long as that creature is about.
            if (!TerminatingOrDeleted(target) && _mobState.IsAlive(target))
                _effects.ResolveTarget(cast.Action, caster, target);

            return;
        }

        if (!TryComp(cast.Action, out CFAreaEffectComponent? area))
        {
            _effects.ResolveTarget(cast.Action, caster, caster);
            return;
        }

        var here = _transform.GetMapCoordinates(caster);
        _effects.ResolveArea(cast.Action, caster, cast.Aim is { } aim && area.Shape != CFAreaShape.Emanation ? aim : here);
    }

    /// <summary>Ends a sustained spell before its time, as a successful dispel does.</summary>
    public void EndSustained(EntityUid caster, CFSustainedCast cast)
    {
        if (TryComp(caster, out CFSustainedCastsComponent? casts))
            casts.Casts.Remove(cast);

        if (TryComp(caster, out CFSustainedSpellsComponent? running))
        {
            CFSustain.End(running, cast.Spell);
            Dirty(caster, running);
        }
    }

    /// <summary>A volley stays aimed until every bolt has been clicked, so the action delay is lifted.</summary>
    [SubscribeLocalEvent]
    private void OnVolleyPerformed(Entity<CFProjectileDeliveryComponent> bolts, ref ActionPerformedEvent args)
    {
        if (!bolts.Comp.IsVolley || bolts.Comp.VolleyLeft <= 0)
            return;

        _actionDelays.RemoveCooldown(bolts.Owner);
    }

    /// <summary>Cantrips resolve at half the caster's level, rounded up. Slotted spells at their slot rank.</summary>
    [SubscribeLocalEvent]
    private void OnContext(Entity<CFSpellComponent> spell, ref CFEffectContextEvent args)
    {
        if (spell.Comp.Rank > 0)
        {
            args.Rank = spell.Comp.ResolvedRank;
            return;
        }

        // A cantrip card holds the cantrip at its lowest rank, whoever plays it.
        if (TryComp(spell, out CFItemSpellComponent? lent) && HasComp<CFSpellCardsComponent>(lent.Item))
        {
            args.Rank = 1;
            return;
        }

        var level = CompOrNull<CFCombatantComponent>(args.User)?.Level ?? 1;
        args.Rank = CFCasting.CantripRank(level);
    }

    /// <summary>
    /// A mode picked from the menu that covers an area around the caster, with no click: Heal and Harm's 3-action
    /// emanation. Modes that do something else on pick belong to their own systems (Prestidigitation, battle forms).
    /// </summary>
    [SubscribeLocalEvent]
    private void OnModeImmediate(Entity<CFSpellComponent> spell, ref CFModeImmediateCastEvent args)
    {
        if (!TryComp(spell, out CFModeChoiceComponent? mode)
            || mode.ChosenOption() is not { AreaShape: not null } chosen
            || !CFModeRequirements.Met(EntityManager, args.User, chosen))
        {
            return;
        }

        if (!_net.IsServer || !TrySpendCast(args.User, spell))
            return;

        _psi.NoteCast(args.User, spell);
        _effects.ResolveModeArea(spell, args.User, chosen, _transform.GetMapCoordinates(args.User));
        FinishCast(args.User);
        args.Success = true;
    }

    private void CastMode(Entity<CFSpellComponent> spell, CFModeChoiceComponent mode, ref CFSpellCastTargetEvent args)
    {
        if (mode.ChosenOption() is { } chosen && !CFModeRequirements.Met(EntityManager, args.Performer, chosen))
        {
            args.Handled = true;
            return;
        }

        // A mode with an area aimed by the click: a cone toward the creature (Directed Channel).
        if (mode.ChosenOption() is { AreaShape: not null } aimed)
        {
            args.Handled = true;
            if (!_net.IsServer || !TrySpendCast(args.Performer, spell))
                return;

            _psi.NoteCast(args.Performer, spell);
            _effects.ResolveModeArea(spell, args.Performer, aimed, _transform.GetMapCoordinates(args.Target));
            FinishCast(args.Performer);
            return;
        }

        if (!_effects.InRange(spell, args.Performer, args.Target))
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("cf-spell-out-of-range"), args.Performer, args.Performer);
            return;
        }

        var trick = new CFModeTargetEvent(args.Performer, args.Target, mode.Chosen);
        RaiseLocalEvent(spell, ref trick);

        // No system owns the mode, so it is a normal cast whose effects read the chosen mode (Command).
        if (!trick.Handled)
        {
            if (_net.IsServer && !CanCastAt(spell, args.Performer, args.Target))
                return;

            args.Handled = true;
            if (!_net.IsServer || !TrySpendCast(args.Performer, spell))
                return;

            _psi.NoteCast(args.Performer, spell);
            _effects.DeliverToTarget(spell, args.Performer, args.Target);
            FinishCast(args.Performer);
            return;
        }

        if (!trick.Success || !TrySpendCast(args.Performer, spell))
            return;

        args.Handled = true;
        if (_net.IsServer)
            FinishCast(args.Performer);
    }

    /// <summary>
    /// One click of a volley. The opening click pays the slot and stores the chosen count.
    /// Each click fires one bolt, so the bolts can go to different creatures.
    /// </summary>
    private void CastVolleyShot(
        Entity<CFSpellComponent> spell,
        CFProjectileDeliveryComponent bolts,
        ref CFSpellCastTargetEvent args)
    {
        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        if (!CanCastAt(spell, args.Performer, args.Target))
            return;

        var opening = false;
        if (bolts.PayThisShot)
        {
            if (!TrySpendCast(args.Performer, spell))
                return;

            bolts.VolleyLeft = bolts.ClampedBolts;
            opening = true;
        }
        else if (bolts.VolleyLeft <= 0)
        {
            return;
        }

        _effects.LaunchBolts(spell, args.Performer, args.Target, 1);
        bolts.VolleyLeft--;
        args.Handled = true;
        if (opening)
            FinishCast(args.Performer);
    }

    private bool CanCastAt(EntityUid spell, EntityUid caster, EntityUid target)
    {
        if (HasComp<CFMessageSpellComponent>(spell) && !EntityManager.System<CFMessageSystem>().CanSend(caster, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-message-unavailable"), caster, caster);
            return false;
        }

        if (HasComp<CFTelekineticHandComponent>(spell)
            && !EntityManager.System<CFTelekineticHandSystem>().CanLift(caster, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-hand-unavailable"), caster, caster);
            return false;
        }

        if (!_effects.CanTarget(spell, caster, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-no-target"), caster, caster);
            return false;
        }

        if (!_effects.InRange(spell, caster, target))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-out-of-range"), caster, caster);
            return false;
        }

        return true;
    }

    /// <summary>Casting ends invisibility and provokes reactive strikes.</summary>
    private void FinishCast(EntityUid caster, bool subtle = false)
    {
        _conditions.NoteAttack(caster);
        _conditions.NoteCast(caster);
        _blood.Finish(caster);
        if (!subtle && !_spellshapes.IsSubtle(caster))
            _strikes.ReactiveStrike(caster);

        _spellshapes.Consume(caster);
    }

    /// <summary>Pays for the cast and shows it, unless the spell is being cast subtly.</summary>
    private bool TrySpendCast(EntityUid caster, Entity<CFSpellComponent> spell)
    {
        // Restrained or fleeing: no casting.
        if (_conditions.CannotCast(caster))
        {
            _popup.PopupEntity(Loc.GetString("cf-cond-cannot-cast"), caster, caster);
            return false;
        }

        // One hex a turn. Checked before anything is paid, because a focus hex never reaches the slot check.
        var hex = _witch.IsHex(spell);
        if (hex && !_witch.HexReady(caster))
        {
            _popup.PopupEntity(Loc.GetString("cf-hex-one-a-turn"), caster, caster);
            return false;
        }

        if (!TrySpend(caster, spell))
            return false;

        if (hex)
            _witch.NoteHex(caster);

        // A Ring of Counterspells made ready takes the spell in. It is paid for, and does nothing else.
        if (EntityManager.System<CFStoredSpellSystem>().TryStore(caster, spell))
            return false;

        var castEv = new CFSpellCastEvent(spell);
        RaiseLocalEvent(caster, ref castEv);
        _reactions.AnswerExploitedCast(caster);

        _blood.Begin(caster, spell);
        EntityManager.System<CFCurseboundSystem>().NoteSpell(caster, spell);

        if (!HasComp<CFMessageSpellComponent>(spell) && !_spellshapes.IsSubtle(caster))
        {
            _vfx.Cast(caster, spell);
            _rolls.Cast(caster, spell);

            _reactions.RecognizeSpell(caster, spell.Comp);

            // An enemy watching may counter it. The slot is gone either way, as it is in the rules.
            if (_reactions.TryCounterspell(caster, spell.Comp))
                return false;
        }

        NoteBespell(caster, spell.Comp);
        _spellshapes.NoteCast(caster, spell.Comp);
        _animist.NoteCast(caster, spell.Comp);
        return true;
    }

    /// <summary>How long after a spell a Strike still carries its energy. The rules say until the end of the turn.</summary>
    public static readonly TimeSpan BespellLasts = TimeSpan.FromSeconds(6);

    /// <summary>A spell was cast, so a character with Bespell Strikes or the like has its next Strike charged.</summary>
    public void NoteBespell(EntityUid caster, CFSpellComponent spell)
    {
        if (!TryComp(caster, out CFCombatOptionsComponent? options) || options.BespellDie <= 0)
            return;

        var cantrip = spell.Rank == 0 && !spell.Focus;
        if (cantrip && !options.BespellCantrips)
            return;

        options.BespellUntil = _timing.CurTime + BespellLasts;
    }

    public bool TrySpend(EntityUid caster, Entity<CFSpellComponent> spell)
    {
        if (_water.BlocksFire(caster, spell.Owner))
        {
            _popup.PopupEntity(Loc.GetString("cf-water-no-fire"), caster, caster);
            return false;
        }

        spell.Comp.CastRank = 0;
        var wanted = spell.Comp.ChosenRank;
        spell.Comp.ChosenRank = 0;
        if (HasComp<CFBattleFormComponent>(caster))
        {
            _popup.PopupEntity(Loc.GetString("cf-battle-form-no-spells"), caster, caster);
            return false;
        }

        // A sustained spell that is still running keeps itself going. Casting it again waits until it has ended.
        if (spell.Comp.Sustained && !spell.Comp.MovesWhenRecast && IsSustaining(caster, spell.Comp.Spell))
        {
            _popup.PopupEntity(Loc.GetString("cf-spell-sustain-wait"), caster, caster);
            return false;
        }

        // A wand, staff or card pays for its own spells.
        if (TryComp(spell, out CFItemSpellComponent? lent))
            return _spellItems.TryPay(caster, spell, lent);

        if (spell.Comp.Focus)
        {
            if (!TryComp<CFFocusPoolComponent>(caster, out var pool))
            {
                _popup.PopupEntity(Loc.GetString("cf-spell-no-focus"), caster, caster);
                return false;
            }


            if (CFFocusSystem.Remaining(pool) <= 0)
            {
                _popup.PopupEntity(Loc.GetString("cf-spell-no-focus"), caster, caster);
                return false;
            }

            pool.FocusSpent++;
            if (spell.Comp.Conflux)
                _activities.RechargeSpellstrike(caster);

            Dirty(caster, pool);
            return true;
        }

        if (TryComp<CFApparitionsComponent>(caster, out var attuned)
            && CFApparitions.UsesSlot(attuned, CFCastingEntries.For(EntityManager, caster, spell.Comp.Entry), spell.Comp.Spell, spell.Comp.Rank))
        {
            if (CFApparitions.Left(attuned, spell.Comp.Rank) <= 0)
            {
                _popup.PopupEntity(Loc.GetString("cf-spell-no-slots"), caster, caster);
                return false;
            }

            CFApparitions.Spend(attuned, spell.Comp.Rank);
            Dirty(caster, attuned);
            return true;
        }

        if (!HasSlot(caster, spell))
        {
            if (spell.Comp.Rank > 0)
                _popup.PopupEntity(Loc.GetString("cf-spell-no-slots"), caster, caster);
            return false;
        }

        if (spell.Comp.Rank <= 0 || !CFCastingEntries.TryFor(EntityManager, caster, spell.Comp.Entry, out var book))
            return true;

        if (spell.Comp.Rank >= book.Slots.Count || book.Slots[spell.Comp.Rank] <= 0)
            return true;

        if (book.Prepared)
        {
            // Drain Bonded Item: a spell already cast today comes back once, at the rank it was cast at.
            if (!CFPreparedSpells.CanCast(book, spell.Comp.Spell, spell.Comp.Rank) && DrainedRank(caster, book, spell.Comp.Spell) is { } drained)
            {
                if (TryComp(caster, out CFBondedItemComponent? bonded))
                {
                    bonded.DrainUntil = TimeSpan.Zero;
                    Dirty(caster, bonded);
                }

                spell.Comp.CastRank = drained;
                return true;
            }

            spell.Comp.CastRank = CFPreparedSpells.Spend(book, spell.Comp.Spell, spell.Comp.Rank, wanted);
            CFCastingEntries.Dirty(EntityManager, caster);
            return true;
        }

        spell.Comp.CastRank = CFPreparedSpells.SpontaneousRank(book, spell.Comp.Spell, spell.Comp.Rank, wanted);
        if (!book.EvolutionSpent && book.EvolutionSpells.Contains(spell.Comp.Spell)
            && spell.Comp.CastRank == CFPreparedSpells.EvolutionRank(book))
        {
            book.EvolutionSpent = true;
            CFCastingEntries.Dirty(EntityManager, caster);
            return true;
        }

        while (book.Expended.Count <= spell.Comp.CastRank)
        {
            book.Expended.Add(0);
        }

        book.Expended[spell.Comp.CastRank]++;
        CFCastingEntries.Dirty(EntityManager, caster);
        return true;
    }

    /// <summary>True when this cast can spend one slot of the spell's rank. Cantrips and creatures without a book always can.</summary>
    public bool HasSlot(EntityUid caster, Entity<CFSpellComponent> spell)
    {
        // A battle form cannot cast.
        if (HasComp<CFBattleFormComponent>(caster))
            return false;

        if (_witch.IsHex(spell) && !_witch.HexReady(caster))
            return false;

        // A running spell that can be moved stays usable, to move it.
        if (spell.Comp.Sustained && IsSustaining(caster, spell.Comp.Spell))
            return spell.Comp.MovesWhenRecast;

        if (TryComp(spell, out CFItemSpellComponent? lent))
            return _spellItems.CanCast(caster, spell, lent);

        if (spell.Comp.Focus)
        {
            if (!TryComp<CFFocusPoolComponent>(caster, out var pool))
                return false;


            return CFFocusSystem.Remaining(pool) > 0;
        }

        if (TryComp<CFApparitionsComponent>(caster, out var attuned)
            && CFApparitions.UsesSlot(attuned, CFCastingEntries.For(EntityManager, caster, spell.Comp.Entry), spell.Comp.Spell, spell.Comp.Rank))
            return CFApparitions.Left(attuned, spell.Comp.Rank) > 0;

        if (spell.Comp.Rank <= 0 || !CFCastingEntries.TryFor(EntityManager, caster, spell.Comp.Entry, out var book))
            return true;

        if (spell.Comp.Rank >= book.Slots.Count || book.Slots[spell.Comp.Rank] <= 0)
            return true;

        if (book.Prepared)
            return CFPreparedSpells.CanCast(book, spell.Comp.Spell, spell.Comp.Rank) || DrainedRank(caster, book, spell.Comp.Spell) != null;

        return CFPreparedSpells.SpontaneousRank(book, spell.Comp.Spell, spell.Comp.Rank) > 0;
    }

    /// <summary>
    /// While Drain Bonded Item is working, the highest rank a spent charge of this spell had, which can be cast again.
    /// Null when there is none, or the drain is not working.
    /// </summary>
    private int? DrainedRank(EntityUid caster, CFCastingEntry book, ProtoId<CFSpellPrototype> spell)
    {
        if (!TryComp(caster, out CFBondedItemComponent? bonded) || _timing.CurTime >= bonded.DrainUntil)
            return null;

        int? rank = null;
        foreach (var slot in book.PreparedSlots)
        {
            if (slot.Spell == spell && slot.Spent && (rank == null || slot.Rank > rank))
                rank = slot.Rank;
        }

        return rank;
    }

    /// <summary>Drain Bonded Item: for 6 seconds, a prepared spell already cast today can be cast once more without a charge.</summary>
    public void DrainBondedItem(EntityUid caster)
    {
        if (!HasComp<CFSpellbookComponent>(caster))
            return;

        var bonded = EnsureComp<CFBondedItemComponent>(caster);
        bonded.DrainUntil = _timing.CurTime + TimeSpan.FromSeconds(6);
        Dirty(caster, bonded);
        _popup.PopupEntity(Loc.GetString("cf-drain-bonded-item"), caster, caster);
    }

    /// <summary>Burns one slot of a rank without casting a spell, for an ability such as Spellstrike. False if none is left.</summary>
    public bool TrySpendAnySlot(EntityUid caster, int rank)
    {
        if (!CFCastingEntries.TryMain(EntityManager, caster, out var book) || rank >= book.Slots.Count || book.Slots[rank] <= 0)
            return false;

        if (book.Prepared)
        {
            if (!CFPreparedSpells.TrySpendAny(book, rank))
                return false;

            CFCastingEntries.Dirty(EntityManager, caster);
            return true;
        }

        var spent = rank < book.Expended.Count ? book.Expended[rank] : 0;
        if (spent >= book.Slots[rank])
            return false;

        while (book.Expended.Count <= rank)
            book.Expended.Add(0);

        book.Expended[rank]++;
        CFCastingEntries.Dirty(EntityManager, caster);
        return true;
    }
}
