using Content.Shared.CF.Companions;

namespace Content.Shared.CF.Party;

/// <summary>
/// Who is in a party with whom. <c>CFFactionSystem.CanHarm</c> and <c>GetAlliance</c> ask here first, so nothing else
/// needs to. The party menu (<c>CFPartyMenuServerSystem</c>) calls <see cref="TryFindByName"/> and <see cref="JoinWith"/>.
/// </summary>
public sealed partial class CFPartySystem : EntitySystem
{
    [Dependency] private EntityQuery<CFPartyComponent> _partyQuery = default!;
    [Dependency] private EntityQuery<CFCompanionComponent> _companionQuery = default!;
    [Dependency] private EntityQuery<CFPlayerCharacterComponent> _playerQuery = default!;

    private int _nextParty;

    /// <summary>The creature's party, or an empty string. A companion, eidolon, thrall or summon is in its owner's.</summary>
    public string PartyOf(EntityUid uid)
    {
        return _partyQuery.TryComp(Leader(uid), out var party) ? party.Party : string.Empty;
    }

    /// <summary>
    /// True for two members of one party, and for a creature and what it owns: a companion and its owner stand together
    /// even with no party at all.
    /// </summary>
    public bool SameParty(EntityUid a, EntityUid b)
    {
        a = Leader(a);
        b = Leader(b);
        if (a == b)
            return true;

        return _partyQuery.TryComp(a, out var partyA)
               && partyA.Party.Length > 0
               && _partyQuery.TryComp(b, out var partyB)
               && partyA.Party == partyB.Party;
    }

    /// <summary>The creature itself, or the owner of a companion, eidolon, thrall or summon.</summary>
    public EntityUid OwnerOf(EntityUid uid)
    {
        return Leader(uid);
    }

    /// <summary>True for a player's character and for what it owns.</summary>
    public bool IsPlayerSide(EntityUid uid)
    {
        return _playerQuery.HasComp(Leader(uid));
    }

    /// <summary>Whether the creature's party has PvP on. A companion has its owner's.</summary>
    public bool Pvp(EntityUid uid)
    {
        return _partyQuery.TryComp(Leader(uid), out var party) && party.Pvp;
    }

    /// <summary>Everyone who shares the creature's PvP switch: its party's members, or the creature alone.</summary>
    public List<EntityUid> PvpGroup(EntityUid mob)
    {
        var party = _partyQuery.CompOrNull(mob)?.Party ?? string.Empty;
        if (party.Length > 0)
            return Members(party);

        return new List<EntityUid> { mob };
    }

    /// <summary>Turns PvP on or off at once for the creature's whole party, or for the creature alone when it has none.</summary>
    public void SetPvp(EntityUid mob, bool on)
    {
        foreach (var member in PvpGroup(mob))
        {
            if (!on)
            {
                EndPvp(member);
                continue;
            }

            var comp = EnsureComp<CFPartyComponent>(member);
            comp.Pvp = true;
            comp.PvpOffAt = TimeSpan.Zero;
            Dirty(member, comp);
        }
    }

    /// <summary>Has PvP turn off at that time for the creature's whole party, or for the creature alone.</summary>
    public void SetPvpOffAt(EntityUid mob, TimeSpan at)
    {
        foreach (var member in PvpGroup(mob))
        {
            if (!_partyQuery.TryComp(member, out var comp) || !comp.Pvp)
                continue;

            comp.PvpOffAt = at;
            Dirty(member, comp);
        }
    }

    /// <summary>Turns PvP off on this one creature. A character in no party then has nothing left to remember.</summary>
    public void EndPvp(EntityUid mob)
    {
        if (!_partyQuery.TryComp(mob, out var comp))
            return;

        comp.Pvp = false;
        comp.PvpOffAt = TimeSpan.Zero;
        Dirty(mob, comp);
        if (comp.Party.Length == 0)
            RemCompDeferred<CFPartyComponent>(mob);
    }

    /// <summary>
    /// Puts the creature in a party, leaving the one it was in. It takes the party's PvP switch as the members have
    /// it, and brings its own to a party nobody is in yet.
    /// </summary>
    public void Join(EntityUid mob, string party)
    {
        var comp = EnsureComp<CFPartyComponent>(mob);
        if (comp.Party == party)
            return;

        foreach (var member in Members(party))
        {
            if (member == mob || !_partyQuery.TryComp(member, out var theirs))
                continue;

            comp.Pvp = theirs.Pvp;
            comp.PvpOffAt = theirs.PvpOffAt;
            break;
        }

        comp.Party = party;
        comp.Leader = false;
        Dirty(mob, comp);
    }

    /// <summary>Who leads the party, if anyone does.</summary>
    public EntityUid? LeaderOf(string party)
    {
        if (party.Length == 0)
            return null;

        var query = EntityQueryEnumerator<CFPartyComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Leader && comp.Party == party)
                return uid;
        }

        return null;
    }

    /// <summary>Makes the creature the one leader of the party it is in.</summary>
    public void SetLeader(EntityUid mob)
    {
        var party = _partyQuery.CompOrNull(mob)?.Party ?? string.Empty;
        if (party.Length == 0)
            return;

        var query = EntityQueryEnumerator<CFPartyComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var leads = uid == mob;
            if (comp.Party != party || comp.Leader == leads)
                continue;

            comp.Leader = leads;
            Dirty(uid, comp);
        }
    }

    /// <summary>
    /// Puts the creature in another creature's party, making a new one when that creature has none. This is adding a
    /// player by name, and befriending a monster in the world.
    /// </summary>
    public void JoinWith(EntityUid mob, EntityUid other)
    {
        var party = PartyOf(other);
        if (party.Length == 0)
        {
            party = NewParty();
            Join(other, party);
        }

        Join(mob, party);
    }

    /// <summary>Takes the creature out of its party. PvP that was on stays on for it, alone, until it is turned off.</summary>
    public void Leave(EntityUid mob)
    {
        if (!_partyQuery.TryComp(mob, out var comp))
            return;

        if (!comp.Pvp)
        {
            RemComp<CFPartyComponent>(mob);
            return;
        }

        comp.Party = string.Empty;
        comp.Leader = false;
        Dirty(mob, comp);
    }

    /// <summary>Every creature with this party on it. A member's companions are not listed.</summary>
    public List<EntityUid> Members(string party)
    {
        var members = new List<EntityUid>();
        if (party.Length == 0)
            return members;

        var query = EntityQueryEnumerator<CFPartyComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Party == party)
                members.Add(uid);
        }

        return members;
    }

    /// <summary>Every party that has someone in it.</summary>
    public HashSet<string> Parties()
    {
        var parties = new HashSet<string>();
        var query = EntityQueryEnumerator<CFPartyComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (comp.Party.Length > 0)
                parties.Add(comp.Party);
        }

        return parties;
    }

    /// <summary>A player character by the name it goes by in the round, whatever the case.</summary>
    public bool TryFindByName(string name, out EntityUid mob)
    {
        var query = EntityQueryEnumerator<CFPlayerCharacterComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (!string.Equals(meta.EntityName, name.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;

            mob = uid;
            return true;
        }

        mob = EntityUid.Invalid;
        return false;
    }

    private string NewParty()
    {
        var taken = Parties();
        string name;
        do
        {
            _nextParty++;
            name = $"Party {_nextParty}";
        } while (taken.Contains(name));

        return name;
    }

    private EntityUid Leader(EntityUid uid)
    {
        return _companionQuery.TryComp(uid, out var companion)
               && companion.Summoner.IsValid()
               && !TerminatingOrDeleted(companion.Summoner)
            ? companion.Summoner
            : uid;
    }
}
