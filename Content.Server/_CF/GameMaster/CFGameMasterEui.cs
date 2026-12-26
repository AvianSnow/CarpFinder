using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Server.CF.WorldSending;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Content.Shared.Humanoid;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Server.GameStates;

namespace Content.Server.CF.GameMaster;

/// <summary>
/// The GM panel's window on the server. Every message is checked for the Admin flag, the target must be a player
/// character, and every change is written to the admin log. The chosen character is kept in the GM's view, so the
/// client can draw its sheet from the real entity wherever it is.
/// </summary>
public sealed partial class CFGameMasterEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ISharedAdminLogManager _log = default!;

    private readonly CFGameMasterSystem _gm;
    private readonly PvsOverrideSystem _pvs;
    private readonly CFWorldSendingSystem _sending;

    private string? _notice;

    /// <summary>Raised once, as the window closes.</summary>
    public event Action? OnClosed;

    /// <summary>The character the GM has chosen, kept in their view.</summary>
    public EntityUid? Watched { get; private set; }

    public CFGameMasterEui()
    {
        IoCManager.InjectDependencies(this);
        _gm = _entities.System<CFGameMasterSystem>();
        _pvs = _entities.System<PvsOverrideSystem>();
        _sending = _entities.System<CFWorldSendingSystem>();
    }

    public override void Opened()
    {
        base.Opened();
        _gm.Changed += OnChanged;
        _admins.OnPermsChanged += OnPermsChanged;
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _gm.Changed -= OnChanged;
        _admins.OnPermsChanged -= OnPermsChanged;
        Watch(null);
        OnClosed?.Invoke();
        OnClosed = null;
    }

    public override EuiStateBase GetNewState()
    {
        if (Watched is not { } watched || Gone(watched))
            return new CFGameMasterEuiState(_gm.Rows(), null, _notice);

        var build = _entities.GetComponentOrNull<CFExperienceComponent>(watched)?.Build?.Clone();
        var species = _entities.GetComponentOrNull<HumanoidProfileComponent>(watched)?.Species.Id;
        return new CFGameMasterEuiState(_gm.Rows(), _entities.GetNetEntity(watched), _notice, build, species);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (!_admins.HasAdminFlag(Player, AdminFlags.Admin))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case CFGmRefreshMessage:
                break;
            case CFGmSelectMessage select:
                Watch(select.Entity is { } net && Character(net) is { } chosen ? chosen : null);
                _notice = null;
                break;
            case CFGmResolveMessage resolve:
                _notice = _gm.Resolve(resolve.Number, resolve.Approve);
                _log.Add(LogType.Action, LogImpact.Medium, $"{Player:player} {(resolve.Approve ? "approved" : "declined")} retraining request #{resolve.Number}: {_notice}");
                break;
            case CFGmGiveXpMessage give when Character(give.Entity) is { } target:
                var count = _gm.GiveXp(target, give.Amount, give.Party);
                var amount = CFGameMasterRules.ClampXp(give.Amount);
                _notice = Loc.GetString(count > 0 ? "cf-gm-gave-xp" : "cf-gm-gave-nothing",
                    ("amount", amount), ("count", count), ("name", Name(target)));
                if (count > 0)
                    _log.Add(LogType.Action, LogImpact.Medium, $"{Player:player} gave {amount} XP to {_entities.ToPrettyString(target):target}{(give.Party ? " and their party" : "")} ({count} characters)");
                break;
            case CFGmGiveCoinsMessage coins when Character(coins.Entity) is { } target:
                var copper = CFGameMasterRules.ClampCopper(coins.Copper);
                var paid = _gm.GiveCoins(target, coins.Copper);
                _notice = Loc.GetString(paid ? "cf-gm-gave-coins" : "cf-gm-gave-nothing",
                    ("copper", copper), ("count", 1), ("name", Name(target)));
                if (paid)
                    _log.Add(LogType.Action, LogImpact.Medium, $"{Player:player} gave {copper} copper to {_entities.ToPrettyString(target):target}");
                break;
            case CFGmGrantSpellMessage spell when Character(spell.Entity) is { } target:
                var granted = _gm.GrantSpell(target, spell.Spell);
                _notice = Loc.GetString(granted ? "cf-gm-granted-spell" : "cf-gm-spell-refused", ("spell", spell.Spell), ("name", Name(target)));
                if (granted)
                    _log.Add(LogType.Action, LogImpact.Medium, $"{Player:player} granted the spell {spell.Spell} to {_entities.ToPrettyString(target):target}");
                break;
            // A forged message may carry no build or species: nothing to apply.
            case CFGmApplyBuildMessage { Build: not null, Species: not null } apply when Character(apply.Entity) is { } target:
                var name = Name(target);
                var before = _entities.ToPrettyString(target);
                var result = _gm.TryApplyBuild(target, apply.Build, apply.Species, out var body, out var left);
                _notice = Loc.GetString("cf-gm-edit-" + result.ToString().ToLowerInvariant(), ("name", name));
                if (left > 0)
                    _notice += " " + Loc.GetString("cf-gm-left-at-feet", ("count", left));
                if (result == CFGmEditResult.Applied)
                {
                    _log.Add(LogType.Action, LogImpact.Medium, $"{Player:player} edited the build of {before:target} (class {apply.Build.Class}, background {apply.Build.Background}, heritage {apply.Build.Heritage}, species {apply.Species}); now {_entities.ToPrettyString(body):target}");
                    if (Watched == target)
                        Watch(body);
                }
                break;
            default:
                // A message naming something that is not a player character: a forged or stale target.
                return;
        }

        StateDirty();
    }

    private EntityUid? Character(NetEntity net)
    {
        return _entities.TryGetEntity(net, out var uid) && _gm.IsCharacter(uid.Value) ? uid.Value : null;
    }

    private bool Gone(EntityUid uid)
    {
        return !_entities.TryGetComponent(uid, out MetaDataComponent? meta) || meta.EntityLifeStage >= EntityLifeStage.Terminating;
    }

    private string Name(EntityUid uid) => _entities.GetComponent<MetaDataComponent>(uid).EntityName;

    private void Watch(EntityUid? uid)
    {
        if (Watched == uid)
            return;

        if (Watched is { } old && !_entities.Deleted(old))
            _pvs.RemoveSessionOverride(old, Player);

        Watched = uid;
        _sending.Show(Player, uid);
        if (uid is { } now)
            _pvs.AddSessionOverride(now, Player);
    }

    private void OnChanged()
    {
        if (Watched is { } watched && Gone(watched))
            Watch(null);

        StateDirty();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admins.HasAdminFlag(Player, AdminFlags.Admin))
            Close();
    }
}
