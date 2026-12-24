using Content.Server.CF.Character;
using Content.Server.CF.Phylactery;
using Content.Server.CF.Shop;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.GameMaster;
using Content.Shared.CF.Party;
using Content.Shared.CF.Shop;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server.CF.GameMaster;

/// <summary>
/// Everything the GM panel can do, as plain methods: the list of player characters, gifts of XP and coins, answers to
/// retraining requests, build edits and granted spells. <see cref="CFGameMasterEui"/> checks the GM's permission and
/// calls these. Nothing here lasts past the round.
/// </summary>
public sealed partial class CFGameMasterSystem : EntitySystem
{
    [Dependency] private CFExperienceSystem _experience = default!;
    [Dependency] private CFPhylacterySystem _phylactery = default!;
    [Dependency] private CFCoinSystem _coins = default!;
    [Dependency] private CFWalletSystem _wallets = default!;
    [Dependency] private CFPartySystem _party = default!;

    /// <summary>Something the panel lists has changed: open panels send their state again.</summary>
    public event Action? Changed;

    public void NoteChanged() => Changed?.Invoke();

    [SubscribeLocalEvent]
    private void OnSpawned(PlayerSpawnCompleteEvent args) => NoteChanged();

    [SubscribeNetworkEvent]
    private void OnLevelUp(CFLevelUpRequestEvent msg, EntitySessionEventArgs args) => NoteChanged();

    [SubscribeNetworkEvent]
    private void OnRetrain(CFRequestRetrainingEvent msg, EntitySessionEventArgs args) => NoteChanged();

    // A player joining or leaving their body changes the name the list shows.
    [SubscribeLocalEvent]
    private void OnAttached(PlayerAttachedEvent args) => NoteChanged();

    [SubscribeLocalEvent]
    private void OnDetached(PlayerDetachedEvent args) => NoteChanged();

    [SubscribeLocalEvent]
    private void OnTerminating(Entity<CFPlayerCharacterComponent> ent, ref EntityTerminatingEvent args) => NoteChanged();

    /// <summary>A player's character: the only thing the panel acts on.</summary>
    public bool IsCharacter(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid)
            && HasComp<CFPlayerCharacterComponent>(uid)
            && HasComp<CFExperienceComponent>(uid)
            && HasComp<CFCombatantComponent>(uid);
    }

    /// <summary>Every player character in the round, by name.</summary>
    public List<CFGmPlayerRow> Rows()
    {
        var rows = new List<CFGmPlayerRow>();
        var query = EntityQueryEnumerator<CFPlayerCharacterComponent, CFExperienceComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out _, out var xp, out var combat))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            CFGmRequest? request = xp.Retraining is { } r ? new CFGmRequest(r.Number, r.Level, r.Slot, r.From, r.To) : null;
            var party = _party.PartyOf(uid);
            rows.Add(new CFGmPlayerRow(
                GetNetEntity(uid),
                Name(uid),
                CompOrNull<ActorComponent>(uid)?.PlayerSession.Name ?? "",
                xp.AncestryId ?? "",
                xp.Build?.Heritage?.Id ?? "",
                combat.BackgroundId ?? "",
                combat.ClassId ?? "",
                combat.Level,
                combat.CurrentHp,
                combat.MaxHp,
                _phylactery.TotalXp(uid),
                _wallets.Carried(uid),
                string.IsNullOrEmpty(party) ? null : party,
                request));
        }

        rows.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    /// <summary>XP to one character, or to every member of its party. Returns how many characters got it.</summary>
    public int GiveXp(EntityUid mob, int amount, bool party)
    {
        amount = CFGameMasterRules.ClampXp(amount);
        if (amount == 0 || !IsCharacter(mob))
            return 0;

        var name = _party.PartyOf(mob);
        var count = party && !string.IsNullOrEmpty(name)
            ? _experience.AwardParty(name, amount).Count
            : _experience.GrantSoloXp(mob, amount, bypassModifiers: true) > 0 ? 1 : 0;

        NoteChanged();
        return count;
    }

    /// <summary>Coins, in copper, into the character's wallet, then its bag, then at its feet.</summary>
    public bool GiveCoins(EntityUid mob, int copper)
    {
        copper = CFGameMasterRules.ClampCopper(copper);
        if (copper == 0 || !IsCharacter(mob))
            return false;

        _coins.Pay(mob, copper);
        NoteChanged();
        return true;
    }

    /// <summary>Approves or declines a retraining request. Returns the text to show the GM.</summary>
    public string Resolve(int number, bool approve)
    {
        var text = _experience.ResolveRetraining(number, approve);
        NoteChanged();
        return text;
    }
}
