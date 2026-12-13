using Content.Server.Chat.Systems;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Phylactery;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server.CF.Phylactery;

/// <summary>
/// The deposit ritual: 12 seconds on the ground, held fast and screaming, before anything is banked. It is a stock
/// do-after on the character, so leaving, dying or being dragged off breaks it, and so do Cancel and closing the window.
/// A withdrawal is the same ritual run backwards, and shorter: the sigil undraws itself, the lightning runs from the
/// character to the Phylactery, the sounds play in reverse, and it hurts as much: the character is prone, held and screaming, with a "weh" at each scream.
/// </summary>
public sealed partial class CFPhylacterySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFSigilVfxSystem _sigils = default!;

    private const string ScreamEmote = "Scream";

    [SubscribeLocalEvent]
    private void OnStartDeposit(Entity<CFPhylacteryComponent> ent, ref CFPhylacteryStartDepositMessage args)
    {
        // A refusal sends the vaults again, so the window gets its buttons back.
        if (TryUser(args.Actor, out var user) && !StartRitual(ent, args.Actor, user))
            _ = Refresh(ent, args.Actor, user);
    }

    [SubscribeLocalEvent]
    private void OnCancelDeposit(Entity<CFPhylacteryComponent> ent, ref CFPhylacteryCancelDepositMessage args)
    {
        CancelRitual(args.Actor);
    }

    /// <summary>Closing the window, or being too far for it to stay open, breaks the ritual off.</summary>
    [SubscribeLocalEvent]
    private void OnUiClosed(Entity<CFPhylacteryComponent> ent, ref BoundUIClosedEvent args)
    {
        if (TryComp(args.Actor, out CFPhylacteryRitualComponent? ritual) && ritual.Phylactery == ent.Owner)
            CancelRitual(args.Actor);
    }

    /// <summary>
    /// Begins the ritual for a character that could deposit now: it goes prone and cannot stand, is held where it
    /// lies, and screams until the ritual's time is up or it is broken off. False if it cannot begin.
    /// With <paramref name="withdraw"/> it is the ritual that gives the vault back.
    /// </summary>
    public bool StartRitual(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, bool withdraw = false)
    {
        if (HasComp<CFPhylacteryRitualComponent>(mob))
            return false;

        if (withdraw ? !MayWithdraw(ent, mob) : !MayDeposit(ent, mob))
            return false;

        if (_busy.Contains(user))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-busy"), ent, mob);
            return false;
        }

        var now = _timing.CurTime;
        var time = withdraw ? ent.Comp.WithdrawTime : ent.Comp.RitualTime;
        var ritual = AddComp<CFPhylacteryRitualComponent>(mob);
        ritual.Phylactery = ent;
        ritual.User = user;
        ritual.StartedAt = now;
        ritual.Duration = time;
        ritual.Withdraw = withdraw;
        ritual.NextScream = now;

        // Down first: being knocked over must not count as moving away.
        _conditions.KnockProne(mob);

        var hold = SpawnAttachedTo(ent.Comp.Hold, Transform(mob).Coordinates);
        ritual.Hold = hold;
        if (TryComp(hold, out CFStickyHoldComponent? sticky))
            sticky.Held = mob;

        _conditions.ApplyGrabbed(mob, hold);

        var args = new DoAfterArgs(EntityManager, mob, time, new CFPhylacteryRitualDoAfterEvent(), eventTarget: mob, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = false,
            NeedHand = false,
            DistanceThreshold = ent.Comp.RitualRange,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
        {
            RemComp<CFPhylacteryRitualComponent>(mob);
            return false;
        }

        ritual.DoAfter = id.Value.Index;
        Dirty(mob, ritual);

        _appearance.SetData(ent, CFPhylacteryVisuals.Active, true);

        // The show: a sigil under the character, smoke, and a first bolt and laugh at once. A withdrawal begins
        // where a deposit ends, with the thunder, and its sigil is the deposit's with the last state first.
        var place = Transform(mob).Coordinates;
        ritual.Sigil = _sigils.Spawn(withdraw ? ent.Comp.WithdrawSigil : ent.Comp.Sigil, place, time);
        ritual.NextBolt = now;
        ritual.NextLaugh = now + TimeSpan.FromSeconds(0.5);
        Spawn(ent.Comp.Smoke, _transform.GetMapCoordinates(mob));
        if (withdraw)
        {
            _audio.PlayPvs(ent.Comp.ReversedFinishSound, mob);
            _popup.PopupEntity(Loc.GetString("cf-phylactery-withdraw-begins"), mob, mob, Content.Shared.Popups.PopupType.Large);
            return true;
        }

        _audio.PlayPvs(ent.Comp.RitualSound, ent);
        _popup.PopupEntity(Loc.GetString("cf-phylactery-ritual-begins"), mob, mob, Content.Shared.Popups.PopupType.LargeCaution);
        return true;
    }

    /// <summary>Breaks the ritual off, if the character is in one. Nothing is banked and it is let go.</summary>
    public void CancelRitual(EntityUid mob)
    {
        // The do-after answers a cancel with its event, and that is where the ritual is cleared away.
        if (TryComp(mob, out CFPhylacteryRitualComponent? ritual))
            _doAfter.Cancel(mob, ritual.DoAfter);
    }

    [SubscribeLocalEvent]
    private void OnRitualDone(Entity<CFPhylacteryRitualComponent> ent, ref CFPhylacteryRitualDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var phylactery = ent.Comp.Phylactery;
        var user = ent.Comp.User;
        var cancelled = args.Cancelled;
        var withdraw = ent.Comp.Withdraw;

        // Let go before the deposit: the reset that follows starts from a character nothing holds.
        RemComp<CFPhylacteryRitualComponent>(ent);

        if (!TryComp(phylactery, out CFPhylacteryComponent? comp))
            return;

        var source = new Entity<CFPhylacteryComponent>(phylactery, comp);
        if (cancelled)
        {
            _popup.PopupEntity(Loc.GetString(withdraw ? "cf-phylactery-withdraw-broken" : "cf-phylactery-ritual-broken"), ent, ent);
            _ = Refresh(source, ent, user);
            return;
        }

        // One last bolt, and the character is lost in smoke: as it is taken apart, or as it is made whole.
        Bolt(source, ent, withdraw);
        Spawn(comp.Smoke, _transform.GetMapCoordinates(ent));
        _audio.PlayPvs(withdraw ? comp.ReversedRitualSound : comp.FinishSound, ent);

        Run(source, ent, user, withdraw ? Withdraw(source, ent, user) : Deposit(source, ent, user));
    }

    /// <summary>However the ritual ends, what held the character lets go.</summary>
    [SubscribeLocalEvent]
    private void OnRitualShutdown(Entity<CFPhylacteryRitualComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Sigil is { } sigil)
            _sigils.End(sigil);

        // The blood stops when the last one in its ritual is done.
        if (!TerminatingOrDeleted(ent.Comp.Phylactery) && !OthersInRitual(ent))
            _appearance.SetData(ent.Comp.Phylactery, CFPhylacteryVisuals.Active, false);

        if (ent.Comp.Hold is not { } hold)
            return;

        // Only its own grip: a monster that grabbed the character meanwhile keeps its hold.
        if (!TerminatingOrDeleted(ent) && TryComp(ent, out CFConditionComponent? cond) && cond.Grabber == hold)
            _conditions.ReleaseGrab(ent);

        if (!TerminatingOrDeleted(hold))
            QueueDel(hold);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFPhylacteryRitualComponent>();
        while (query.MoveNext(out var uid, out var ritual))
        {
            if (TryComp(ritual.Phylactery, out CFPhylacteryComponent? phylactery))
            {
                if (now >= ritual.NextBolt)
                {
                    ritual.NextBolt = now + phylactery.BoltInterval;
                    Bolt((ritual.Phylactery, phylactery), uid, ritual.Withdraw);
                }

                if (now >= ritual.NextLaugh)
                {
                    ritual.NextLaugh = now + phylactery.LaughInterval;
                    _audio.PlayPvs(ritual.Withdraw ? phylactery.ReversedLaughSound : phylactery.LaughSound, ritual.Phylactery);
                }
            }

            if (now < ritual.NextScream)
                continue;

            var interval = phylactery?.ScreamInterval ?? TimeSpan.FromSeconds(2);
            ritual.NextScream = now + interval;

            // It hurts, whatever else the character could or could not do just now.
            _chat.TryEmoteWithChat(uid, ScreamEmote, ChatTransmitRange.Normal, ignoreActionBlocker: true, forceEmote: true);

            // A soul going back in is heard too.
            if (ritual.Withdraw && phylactery != null)
                _audio.PlayPvs(phylactery.WithdrawCrySound, uid);
        }
    }

    private bool OthersInRitual(Entity<CFPhylacteryRitualComponent> ent)
    {
        var query = EntityQueryEnumerator<CFPhylacteryRitualComponent>();
        while (query.MoveNext(out var uid, out var other))
        {
            if (uid != ent.Owner && other.Phylactery == ent.Comp.Phylactery)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Lightning from the Phylactery to the character, with sparks where it lands. Reversed, it leaps from the
    /// character to the Phylactery. Only for show.
    /// </summary>
    private void Bolt(Entity<CFPhylacteryComponent> ent, EntityUid mob, bool reversed = false)
    {
        if (reversed)
        {
            _vfx.Beam(ent, mob, ent);
            Spawn(ent.Comp.Sparks, _transform.GetMapCoordinates(ent));
            _audio.PlayPvs(ent.Comp.ReversedBoltSound, ent);
            return;
        }

        _vfx.Beam(ent, ent, mob);
        Spawn(ent.Comp.Sparks, _transform.GetMapCoordinates(mob));
        _audio.PlayPvs(ent.Comp.BoltSound, mob);
    }

    /// <summary>Whether the character has a vault to ask for. What is in it is only known when it is emptied.</summary>
    private bool MayWithdraw(Entity<CFPhylacteryComponent> ent, EntityUid mob)
    {
        if (TryGetClass(mob, out _))
            return true;

        _popup.PopupEntity(Loc.GetString("cf-phylactery-no-class"), ent, mob);
        return false;
    }

    /// <summary>Whether the character could deposit now. Says why not.</summary>
    private bool MayDeposit(Entity<CFPhylacteryComponent> ent, EntityUid mob)
    {
        if (!TryGetClass(mob, out _))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-no-class"), ent, mob);
            return false;
        }

        if (!_reset.CanReset(mob))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-cannot-reset"), ent, mob);
            return false;
        }

        if (TotalXp(mob) <= 0 && _wallets.Carried(mob) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-nothing-to-deposit"), ent, mob);
            return false;
        }

        return true;
    }
}
