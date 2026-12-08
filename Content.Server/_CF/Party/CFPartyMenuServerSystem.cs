using Content.Server.Jobs;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Party;

/// <summary>
/// The party menu's server half: invites by name, answers, removing a member, starting a new party, and the state the
/// window draws. Everything a client asks is checked here. Who is in which party stays with <see cref="CFPartySystem"/>.
/// </summary>
public sealed partial class CFPartyMenuServerSystem : EntitySystem
{
    [Dependency] private CFPartySystem _party = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [EventSubscription]
    private void OnRequest(CFPartyRequestStateEvent msg, EntitySessionEventArgs args)
    {
        Send(args.SenderSession, string.Empty);
    }

    [EventSubscription]
    private void OnInvite(CFPartyInviteEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        Invite(user, msg.Name, out var notice);
        Send(args.SenderSession, notice);
    }

    [EventSubscription]
    private void OnAnswer(CFPartyAnswerInviteEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        Answer(user, GetEntity(msg.From), msg.Accept, out var notice);
        Send(args.SenderSession, notice);
    }

    [EventSubscription]
    private void OnRemove(CFPartyRemoveEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        Remove(user, GetEntity(msg.Member), out var notice);
        Send(args.SenderSession, notice);
    }

    [EventSubscription]
    private void OnNew(CFPartyNewEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        NewParty(user, msg.Name, out var notice);
        Send(args.SenderSession, notice);
    }

    private void Send(ICommonSession session, string notice)
    {
        var state = BuildState(session.AttachedEntity);
        state.Notice = notice;
        RaiseNetworkEvent(state, session);
    }

    /// <summary>Only a player's character uses the menu: not a ghost, and not a monster a ghost took.</summary>
    public bool CanUse(EntityUid? user)
    {
        return user is { } uid && HasComp<CFPlayerCharacterComponent>(uid);
    }

    /// <summary>
    /// Asks the player character of that name to join the user's party. Nobody is added until they accept.
    /// A part of a name is enough when only one character has it. In a party with a leader, only the leader asks.
    /// </summary>
    public bool Invite(EntityUid user, string name, out string notice)
    {
        if (!CanUse(user))
        {
            notice = Loc.GetString("cf-party-notice-no-body");
            return false;
        }

        if (!TryFind(name, out var target, out notice))
            return false;

        var targetName = Name(target);
        if (target == user)
        {
            notice = Loc.GetString("cf-party-notice-yourself");
            return false;
        }

        var party = PartyOn(user);
        if (!MayInvite(user, party))
        {
            notice = Loc.GetString("cf-party-notice-leader-invites", ("name", LeaderName(party)));
            return false;
        }

        if (party.Length > 0 && _party.SameParty(user, target))
        {
            notice = Loc.GetString("cf-party-notice-already-member", ("name", targetName));
            return false;
        }

        var invites = EnsureComp<CFPartyInvitesComponent>(target);
        Prune(invites);
        if (invites.From.Contains(user))
        {
            notice = Loc.GetString("cf-party-notice-already-invited", ("name", targetName));
            return false;
        }

        if (invites.From.Count >= CFPartyRules.MaxInvites)
        {
            notice = Loc.GetString("cf-party-notice-too-many", ("name", targetName));
            return false;
        }

        invites.From.Add(user);
        _popup.PopupEntity(Loc.GetString("cf-party-popup-invited", ("name", Name(user))), target, target, PopupType.Medium);
        notice = Loc.GetString("cf-party-notice-invited", ("name", targetName));
        return true;
    }

    /// <summary>Accepts or declines an invite. Accepting leaves the party the user was in.</summary>
    public bool Answer(EntityUid user, EntityUid from, bool accept, out string notice)
    {
        notice = string.Empty;
        if (!TryComp(user, out CFPartyInvitesComponent? invites) || !invites.From.Remove(from))
        {
            notice = Loc.GetString("cf-party-notice-invite-gone");
            return false;
        }

        if (invites.From.Count == 0)
            RemComp<CFPartyInvitesComponent>(user);

        if (TerminatingOrDeleted(from))
        {
            notice = Loc.GetString("cf-party-notice-invite-gone");
            return false;
        }

        if (!accept)
        {
            _popup.PopupEntity(Loc.GetString("cf-party-popup-declined", ("name", Name(user))), from, from);
            return true;
        }

        // The one who asked may have joined someone else's party since.
        var theirs = PartyOn(from);
        if (!MayInvite(from, theirs))
        {
            notice = Loc.GetString("cf-party-notice-invite-gone");
            return false;
        }

        var old = PartyOn(user);
        _party.JoinWith(user, from);

        // An invite from someone with no party made one: it is theirs to lead.
        if (theirs.Length == 0)
            _party.SetLeader(from);

        Leader(old);
        _popup.PopupEntity(Loc.GetString("cf-party-popup-joined", ("name", Name(user))), from, from);
        notice = Loc.GetString("cf-party-notice-joined", ("party", _party.PartyOf(user)));
        return true;
    }

    /// <summary>
    /// Takes a member out of the user's own party. Only its leader removes someone else, so in a job's party, such as
    /// Adventurers, nobody does. Naming yourself is leaving, which anyone may. A leader who leaves is followed by the
    /// next member.
    /// </summary>
    public bool Remove(EntityUid user, EntityUid member, out string notice)
    {
        notice = string.Empty;
        var party = PartyOn(user);
        if (party.Length == 0
            || !TryComp(member, out CFPartyComponent? theirs)
            || theirs.Party != party)
        {
            notice = Loc.GetString("cf-party-notice-not-member");
            return false;
        }

        if (member != user && JobParty(party) != null)
        {
            notice = Loc.GetString("cf-party-notice-job-party", ("party", party));
            return false;
        }

        if (member != user && Leader(party) != user)
        {
            notice = Loc.GetString("cf-party-notice-leader-removes", ("name", LeaderName(party)));
            return false;
        }

        _party.Leave(member);
        if (member == user)
        {
            Leader(party);
            notice = Loc.GetString("cf-party-notice-left", ("party", party));
            return true;
        }

        _popup.PopupEntity(Loc.GetString("cf-party-popup-removed", ("name", Name(user)), ("party", party)),
            member, member, PopupType.Medium);
        notice = Loc.GetString("cf-party-notice-removed", ("name", Name(member)));
        return true;
    }

    /// <summary>
    /// Starts a party of that name with the user alone in it, as its leader. The party they were in keeps its name and
    /// everyone else in it. A name another party has is refused, a job's party included: taking it would be joining it uninvited.
    /// </summary>
    public bool NewParty(EntityUid user, string name, out string notice)
    {
        if (!CanUse(user))
        {
            notice = Loc.GetString("cf-party-notice-no-body");
            return false;
        }

        if (CFPartyRules.CleanName(name) is not { } clean)
        {
            notice = Loc.GetString("cf-party-notice-bad-name", ("max", CFPartyRules.MaxNameLength));
            return false;
        }

        if (JobParty(clean) is { } job)
        {
            notice = Loc.GetString("cf-party-notice-name-taken", ("party", job));
            return false;
        }

        foreach (var taken in _party.Parties())
        {
            if (string.Equals(taken, clean, StringComparison.OrdinalIgnoreCase))
            {
                notice = Loc.GetString("cf-party-notice-name-taken", ("party", taken));
                return false;
            }
        }

        var old = PartyOn(user);
        _party.Join(user, clean);
        _party.SetLeader(user);
        Leader(old);
        notice = Loc.GetString("cf-party-notice-created", ("party", clean));
        return true;
    }

    /// <summary>
    /// Who leads the party. A job's party has nobody. Any other party with no leader left, because they went or it
    /// was made without one, gets its first player character by name, who is told.
    /// </summary>
    public EntityUid? Leader(string party)
    {
        if (party.Length == 0 || JobParty(party) != null)
            return null;

        if (_party.LeaderOf(party) is { } leader)
            return leader;

        EntityUid? next = null;
        foreach (var member in _party.Members(party))
        {
            if (!HasComp<CFPlayerCharacterComponent>(member))
                continue;

            if (next == null || string.Compare(Name(member), Name(next.Value), StringComparison.OrdinalIgnoreCase) < 0)
                next = member;
        }

        if (next is not { } chosen)
            return null;

        _party.SetLeader(chosen);
        _popup.PopupEntity(Loc.GetString("cf-party-popup-leader", ("party", party)), chosen, chosen, PopupType.Medium);
        return chosen;
    }

    /// <summary>With no party yet, in a job's party, or as the leader.</summary>
    private bool MayInvite(EntityUid user, string party)
    {
        return party.Length == 0 || JobParty(party) != null || Leader(party) == user;
    }

    private string LeaderName(string party)
    {
        return Leader(party) is { } leader ? Name(leader) : string.Empty;
    }

    /// <summary>The party on the creature itself, not its owner's.</summary>
    private string PartyOn(EntityUid uid)
    {
        return CompOrNull<CFPartyComponent>(uid)?.Party ?? string.Empty;
    }

    /// <summary>
    /// The party a job puts its characters in (<see cref="CFJoinsPartyComponent"/> in the job's special) that has this
    /// name, whatever the case, or null. Such a party is nobody's to change: no member removes another from it, and
    /// its name cannot be taken, even while nobody is in it.
    /// </summary>
    public string? JobParty(string name)
    {
        if (name.Length == 0)
            return null;

        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            foreach (var special in job.Special)
            {
                if (special is AddComponentSpecial add
                    && add.Components.TryGetComponent<CFJoinsPartyComponent>(Factory, out var joins)
                    && string.Equals(joins.Party, name, StringComparison.OrdinalIgnoreCase))
                {
                    return joins.Party;
                }
            }
        }

        return null;
    }

    /// <summary>What the menu shows this body. Without a party, the player alone.</summary>
    public CFPartyStateEvent BuildState(EntityUid? user)
    {
        var state = new CFPartyStateEvent { CanUse = CanUse(user) };
        if (user is not { } uid || !state.CanUse)
            return state;

        state.Party = PartyOn(uid);
        var leader = Leader(state.Party);
        state.CanInvite = MayInvite(uid, state.Party);
        state.CanRemove = leader == uid;
        if (state.Party.Length == 0)
        {
            state.Members.Add(MemberState(uid, uid));
        }
        else
        {
            foreach (var member in _party.Members(state.Party))
            {
                state.Members.Add(MemberState(member, uid));
            }

            state.Members.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        if (!TryComp(uid, out CFPartyInvitesComponent? invites))
            return state;

        Prune(invites);
        foreach (var from in invites.From)
        {
            state.Invites.Add(new CFPartyInviteState
            {
                From = GetNetEntity(from),
                Name = Name(from),
                Party = _party.PartyOf(from),
            });
        }

        return state;
    }

    private CFPartyMemberState MemberState(EntityUid member, EntityUid viewer)
    {
        var status = CFPartyStatus.Alive;
        if (_mobState.IsDead(member))
            status = CFPartyStatus.Dead;
        else if (_mobState.IsCritical(member))
            status = CFPartyStatus.Dying;

        var info = string.Empty;
        if (TryComp(member, out CFCombatantComponent? combat))
        {
            info = combat.ClassId != null && _prototypes.TryIndex<CFClassPrototype>(combat.ClassId, out var cls)
                ? Loc.GetString("cf-party-member-info", ("level", combat.Level), ("class", Loc.GetString(cls.Name)))
                : Loc.GetString("cf-party-member-info-no-class", ("level", combat.Level));
        }

        return new CFPartyMemberState
        {
            Entity = GetNetEntity(member),
            Name = Name(member),
            Info = info,
            Status = status,
            IsSelf = member == viewer,
            IsLeader = CompOrNull<CFPartyComponent>(member)?.Leader ?? false,
        };
    }

    /// <summary>A player character by its whole name, or by a part of it only one of them has.</summary>
    private bool TryFind(string name, out EntityUid found, out string notice)
    {
        found = EntityUid.Invalid;
        notice = string.Empty;
        name = name.Trim();
        if (name.Length == 0 || name.Length > 128)
        {
            notice = Loc.GetString("cf-party-notice-no-name");
            return false;
        }

        if (_party.TryFindByName(name, out found))
            return true;

        var matches = 0;
        var query = EntityQueryEnumerator<CFPlayerCharacterComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (!meta.EntityName.Contains(name, StringComparison.OrdinalIgnoreCase))
                continue;

            matches++;
            found = uid;
        }

        if (matches == 1)
            return true;

        found = EntityUid.Invalid;
        notice = matches == 0
            ? Loc.GetString("cf-party-notice-nobody", ("name", name))
            : Loc.GetString("cf-party-notice-several", ("name", name), ("count", matches));
        return false;
    }

    /// <summary>Inviters whose bodies are gone no longer count.</summary>
    private void Prune(CFPartyInvitesComponent invites)
    {
        invites.From.RemoveAll(from => TerminatingOrDeleted(from));
    }
}
