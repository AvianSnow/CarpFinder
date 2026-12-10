using System.Threading.Tasks;
using Content.Server.CF.Character;
using Content.Server.CF.Shop;
using Content.Server.Database;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.Phylactery;
using Content.Shared.CF.Shop;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.CF.Phylactery;

/// <summary>
/// Runs Phylacteries: banks a character's XP and coins in the database for its class, gives them back, and keeps
/// the decay countdown. Every request waits for the database, and a player has one request under way at a time.
/// </summary>
public sealed partial class CFPhylacterySystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private CFWalletSystem _wallets = default!;
    [Dependency] private CFCoinSystem _coins = default!;
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFCharacterResetSystem _reset = default!;

    /// <summary>
    /// Players with a request waiting on the database. It is not game state: it only lives as long as those requests
    /// do, and a second request from the same player is refused meanwhile, so nothing can be banked or taken twice.
    /// </summary>
    private readonly HashSet<NetUserId> _busy = new();

    [SubscribeLocalEvent]
    private void OnUiOpened(Entity<CFPhylacteryComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (TryUser(args.Actor, out var user))
            _ = Refresh(ent, args.Actor, user);
    }

    [SubscribeLocalEvent]
    private void OnDeposit(Entity<CFPhylacteryComponent> ent, ref CFPhylacteryDepositMessage args)
    {
        if (TryUser(args.Actor, out var user))
            Run(ent, args.Actor, user, Deposit(ent, args.Actor, user));
    }

    [SubscribeLocalEvent]
    private void OnWithdraw(Entity<CFPhylacteryComponent> ent, ref CFPhylacteryWithdrawMessage args)
    {
        if (TryUser(args.Actor, out var user))
            Run(ent, args.Actor, user, Withdraw(ent, args.Actor, user));
    }

    [SubscribeLocalEvent]
    private void OnRestoreTimer(Entity<CFPhylacteryComponent> ent, ref CFPhylacteryRestoreTimerMessage args)
    {
        if (TryUser(args.Actor, out var user))
            Run(ent, args.Actor, user, RestoreTimer(ent, args.Actor, user));
    }

    /// <summary>
    /// Sees a request from the window through. One that was refused sent nothing, so the vaults are sent again: the
    /// window holds its buttons until it hears back.
    /// </summary>
    private async void Run(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, Task<bool> request)
    {
        try
        {
            if (!await request)
                await Refresh(ent, mob, user);
        }
        catch (Exception e)
        {
            Log.Error($"A Phylactery request from {user} failed: {e}");
        }
    }

    private bool TryUser(EntityUid mob, out NetUserId user)
    {
        user = default;
        if (!TryComp(mob, out ActorComponent? actor))
            return false;

        user = actor.PlayerSession.UserId;
        return true;
    }

    /// <summary>
    /// The class whose vault this character may use: its own. Only a player's character has one, so a monster a
    /// ghost took over, or a companion, banks nothing.
    /// </summary>
    public bool TryGetClass(EntityUid mob, out string classId)
    {
        classId = string.Empty;
        if (!HasComp<CFPlayerCharacterComponent>(mob)
            || !HasComp<CFExperienceComponent>(mob)
            || !TryComp(mob, out CFCombatantComponent? combat)
            || string.IsNullOrEmpty(combat.ClassId))
        {
            return false;
        }

        classId = combat.ClassId;
        return true;
    }

    /// <summary>All the XP the character has earned, levels taken included.</summary>
    public int TotalXp(EntityUid mob)
    {
        if (!TryComp(mob, out CFExperienceComponent? xp) || !TryComp(mob, out CFCombatantComponent? combat))
            return 0;

        return CFPhylacteryRules.TotalXp(combat.Level, xp.Xp, CFExperienceComponent.XpPerLevel);
    }

    /// <summary>Reads the player's vaults, taking the decay they owe, and shows them in the window.</summary>
    public async Task Refresh(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        try
        {
            var vaults = await _db.CFGetPhylacteryVaults(user, now);
            SendVaults(ent, mob, vaults, now);
        }
        catch (Exception e)
        {
            Log.Error($"Reading the Phylactery vaults of {user} failed: {e}");
        }
    }

    /// <summary>
    /// Banks all the character's XP and every coin it carries in the vault of its class, less the fee, and sends it
    /// back to level 1. The coins are taken at once and given back if the database refuses; the character is only
    /// reset once the database has what it gave up.
    /// </summary>
    public async Task<bool> Deposit(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, DateTime? nowUtc = null)
    {
        if (!TryGetClass(mob, out var classId))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-no-class"), ent, mob);
            return false;
        }

        if (!_reset.CanReset(mob))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-cannot-reset"), ent, mob);
            return false;
        }

        var xp = TotalXp(mob);
        var copper = _wallets.Carried(mob);
        if (xp <= 0 && copper <= 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-nothing-to-deposit"), ent, mob);
            return false;
        }

        if (!Begin(ent, mob, user))
            return false;

        try
        {
            // Out of the character's hands before the wait, so they cannot be spent while the database works.
            foreach (var coins in _wallets.CarriedCoins(mob))
            {
                Del(coins);
            }

            var now = nowUtc ?? DateTime.UtcNow;
            List<CFPhylacteryVaultRecord> vaults;
            try
            {
                vaults = await _db.CFDepositPhylactery(
                    user,
                    classId,
                    CFPhylacteryRules.AfterFee(xp),
                    CFPhylacteryRules.AfterFee(copper),
                    now);
            }
            catch (Exception e)
            {
                Log.Error($"Phylactery deposit for {user} ({classId}) failed: {e}");
                if (!TerminatingOrDeleted(mob))
                {
                    _coins.Pay(mob, copper);
                    _popup.PopupEntity(Loc.GetString("cf-phylactery-failed"), mob, mob, PopupType.MediumCaution);
                }

                return false;
            }

            Log.Info($"{user} banked {xp} XP and {copper} cp as {classId} ({ToPrettyString(mob)}).");

            // The body went while the database worked. What it gave up is banked, and there is nothing left to reset.
            if (TerminatingOrDeleted(mob))
                return true;

            // XP that arrived during the wait was not banked, so it is not lost either.
            var late = Math.Max(0, TotalXp(mob) - xp);
            _reset.ResetToLevelOne(mob);
            if (late > 0)
                _experience.GrantSoloXp(mob, late);

            if (!TerminatingOrDeleted(ent))
                _audio.PlayPvs(ent.Comp.DepositSound, ent);

            _popup.PopupEntity(Loc.GetString("cf-phylactery-deposited",
                    ("xp", CFPhylacteryRules.AfterFee(xp)),
                    ("coins", CFCoins.FormatPrice((int) CFPhylacteryRules.AfterFee(copper)))),
                mob, mob, PopupType.Large);

            SendVaults(ent, mob, vaults, now);
            return true;
        }
        finally
        {
            End(ent, mob, user);
        }
    }

    /// <summary>
    /// Gives the character everything in the vault of its class: the XP to it alone and as it is, and the coins to
    /// its wallet. The vault is emptied in the database first.
    /// </summary>
    public async Task<bool> Withdraw(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, DateTime? nowUtc = null)
    {
        if (!TryGetClass(mob, out var classId))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-no-class"), ent, mob);
            return false;
        }

        if (!Begin(ent, mob, user))
            return false;

        try
        {
            var now = nowUtc ?? DateTime.UtcNow;
            CFPhylacteryWithdrawal taken;
            try
            {
                taken = await _db.CFWithdrawPhylactery(user, classId, now);
            }
            catch (Exception e)
            {
                Log.Error($"Phylactery withdrawal for {user} ({classId}) failed: {e}");
                if (!TerminatingOrDeleted(mob))
                    _popup.PopupEntity(Loc.GetString("cf-phylactery-failed"), mob, mob, PopupType.MediumCaution);

                return false;
            }

            var xp = (int) Math.Min(taken.Xp, int.MaxValue);
            var copper = (int) Math.Min(taken.Copper, int.MaxValue);

            // Nobody left to give it to: it goes back in, with no fee.
            if (TerminatingOrDeleted(mob))
            {
                if (xp > 0 || copper > 0)
                    await _db.CFDepositPhylactery(user, classId, xp, copper, now);

                return false;
            }

            if (xp <= 0 && copper <= 0)
            {
                _popup.PopupEntity(Loc.GetString("cf-phylactery-empty"), ent, mob);
                SendVaults(ent, mob, taken.Vaults, now);
                return false;
            }

            Log.Info($"{user} took {xp} XP and {copper} cp out as {classId} ({ToPrettyString(mob)}).");
            _experience.GrantSoloXp(mob, xp, bypassModifiers: true);
            _coins.Pay(mob, copper);

            if (!TerminatingOrDeleted(ent))
                _audio.PlayPvs(ent.Comp.WithdrawSound, ent);

            _popup.PopupEntity(Loc.GetString("cf-phylactery-withdrawn",
                    ("xp", xp),
                    ("coins", CFCoins.FormatPrice(copper))),
                mob, mob, PopupType.Large);

            SendVaults(ent, mob, taken.Vaults, now);
            return true;
        }
        finally
        {
            End(ent, mob, user);
        }
    }

    /// <summary>
    /// Starts the day's countdown of the character's class vault over. Whole days already gone by are still paid for.
    /// </summary>
    public async Task<bool> RestoreTimer(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user, DateTime? nowUtc = null)
    {
        if (!TryGetClass(mob, out var classId))
        {
            _popup.PopupEntity(Loc.GetString("cf-phylactery-no-class"), ent, mob);
            return false;
        }

        if (!Begin(ent, mob, user))
            return false;

        try
        {
            var now = nowUtc ?? DateTime.UtcNow;
            List<CFPhylacteryVaultRecord> vaults;
            try
            {
                vaults = await _db.CFRestorePhylacteryTimer(user, classId, now);
            }
            catch (Exception e)
            {
                Log.Error($"Restoring the Phylactery timer of {user} ({classId}) failed: {e}");
                if (!TerminatingOrDeleted(mob))
                    _popup.PopupEntity(Loc.GetString("cf-phylactery-failed"), mob, mob, PopupType.MediumCaution);

                return false;
            }

            if (TerminatingOrDeleted(mob))
                return true;

            _popup.PopupEntity(Loc.GetString("cf-phylactery-timer-restored"), ent, mob);
            SendVaults(ent, mob, vaults, now);
            return true;
        }
        finally
        {
            End(ent, mob, user);
        }
    }

    /// <summary>Takes the player's lock. False, with a word to the player, if an earlier request is still under way.</summary>
    private bool Begin(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user)
    {
        if (_busy.Add(user))
            return true;

        _popup.PopupEntity(Loc.GetString("cf-phylactery-busy"), ent, mob);
        return false;
    }

    private void End(Entity<CFPhylacteryComponent> ent, EntityUid mob, NetUserId user)
    {
        _busy.Remove(user);
    }

    private void SendVaults(Entity<CFPhylacteryComponent> ent, EntityUid mob, List<CFPhylacteryVaultRecord> vaults, DateTime now)
    {
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(mob) || !_ui.IsUiOpen(ent.Owner, CFPhylacteryUiKey.Key, mob))
            return;

        var rows = new List<CFPhylacteryVaultRow>();
        foreach (var vault in vaults)
        {
            rows.Add(new CFPhylacteryVaultRow(
                vault.ClassId,
                vault.Xp,
                vault.Copper,
                CFPhylacteryRules.UntilDecay(vault.LastDecayProcessedUtc, now)));
        }

        TryGetClass(mob, out var classId);
        _ui.ServerSendUiMessage(ent.Owner, CFPhylacteryUiKey.Key,
            new CFPhylacteryVaultsMessage(classId.Length > 0 ? classId : null, rows), mob);
    }
}
