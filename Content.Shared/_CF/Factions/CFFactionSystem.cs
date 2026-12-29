using Content.Shared.CF.Quests;
using Content.Shared.CF.Shop;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Party;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Factions;

/// <summary>
/// Who can hurt whom. Party members (<see cref="CFPartySystem"/>) cannot damage each other, and two players of
/// different parties only while both parties have PvP on. Factions say the rest: Opposition is hunted, and Neutrals
/// do not hunt other Neutrals but may still be struck.
/// </summary>
public sealed partial class CFFactionSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private CFPartySystem _party = default!;

    private readonly Dictionary<string, string> _jobFactions = new();
    private readonly List<EntityUid> _hostileRemove = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        RebuildJobMap();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<CFFactionPrototype>())
            RebuildJobMap();
    }

    private void RebuildJobMap()
    {
        _jobFactions.Clear();
        foreach (var faction in _prototypes.EnumeratePrototypes<CFFactionPrototype>())
        {
            foreach (var job in faction.Jobs)
                _jobFactions[job.Id] = faction.ID;
        }
    }

    [SubscribeLocalEvent]
    private void OnGettingAttacked(Entity<CFFactionComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (args.Cancelled || args.Disarm)
            return;

        if (CanHarm(args.Attacker, ent.Owner))
            return;

        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<CFFactionComponent> ent, ref ExaminedEvent args)
    {
        if (!_prototypes.TryIndex(ent.Comp.Faction, out CFFactionPrototype? faction))
            return;

        args.PushMarkup(Loc.GetString("cf-faction-examine", ("faction", Loc.GetString(faction.Name))));
        if (_party.PartyOf(ent) is { Length: > 0 } party)
            args.PushMarkup(Loc.GetString("cf-party-examine", ("party", party)));
        if (_party.IsPlayerSide(ent) && _party.Pvp(ent))
            args.PushMarkup(Loc.GetString("cf-party-pvp-examine"));
    }

    public void AssignJob(EntityUid mob, string? jobId)
    {
        var faction = jobId != null && _jobFactions.TryGetValue(jobId, out var id)
            ? id
            : "Neutral";
        SetFaction(mob, faction);
    }

    public void SetFaction(EntityUid mob, ProtoId<CFFactionPrototype> faction)
    {
        var comp = EnsureComp<CFFactionComponent>(mob);
        if (comp.Faction == faction)
            return;

        comp.Faction = faction;
        Dirty(mob, comp);
    }

    /// <summary>
    /// False for two members of one party, for two creatures whose factions make them a party, such as monsters and
    /// Villains, and for two players unless both their parties have PvP on. Everyone else can be hurt.
    /// </summary>
    public bool CanHarm(EntityUid attacker, EntityUid target)
    {
        if (attacker == target)
            return false;

        // The shopkeeper who stands in for a merchant is the one shop players have: nobody harms him.
        if (TryComp(attacker, out CFCompanionComponent? pet) && pet.Loyal && pet.Summoner == target)
            return false;

        if (HasComp<CFShopkeeperComponent>(target))
            return false;

        // What a quest put in the players' care is harmed by monsters alone.
        if (HasComp<CFQuestChargeComponent>(target) && _party.IsPlayerSide(Side(attacker)))
            return false;

        // A confused creature has no allies.
        if (TryComp(attacker, out CFConditionComponent? confused) && confused.Values.ContainsKey(CFConditionKind.Confused))
            return true;

        // A controlled creature stands where its controller stands.
        attacker = Side(attacker);
        target = Side(target);
        if (attacker == target)
            return false;

        // Nobody hurts their own party.
        if (_party.SameParty(attacker, target))
            return false;

        // Two players, or what they own, fight only while both their parties have PvP on. A Villain is the players'
        // enemy by faction, and needs no switch.
        if (_party.IsPlayerSide(attacker)
            && _party.IsPlayerSide(target)
            && GetAlliance(_party.OwnerOf(attacker), _party.OwnerOf(target)) != CFAlliance.Opposition)
        {
            return _party.Pvp(attacker) && _party.Pvp(target);
        }

        if (!HasComp<CFFactionComponent>(attacker) || !HasComp<CFFactionComponent>(target))
            return true;

        return GetAlliance(attacker, target) != CFAlliance.Party;
    }

    /// <summary>
    /// Companions may attack a neutral when directed, but should never pick one as prey on their own.
    /// Both sight and the movement feelers can supply a target, even on an unclaimed riding animal.
    /// </summary>
    public bool CanHunt(EntityUid attacker, EntityUid target)
    {
        if (!CanHarm(attacker, target))
            return false;

        return !TryComp(attacker, out CFCompanionComponent? pet)
            || !pet.Peaceful && !pet.Recalled && (pet.Target == target || GetAlliance(attacker, target) == CFAlliance.Opposition);
    }

    /// <summary>Whose side a creature is on: its controller's while it is controlled, otherwise its own.</summary>
    public EntityUid Side(EntityUid uid)
    {
        // A mirror image is its owner, for every purpose of sides.
        if (TryComp(uid, out Content.Shared.CF.Classes.CFMirrorImageComponent? image) && !TerminatingOrDeleted(image.Original))
            uid = image.Original;

        return TryComp(uid, out CFConditionComponent? cond)
               && cond.Controller is { } controller
               && cond.Values.ContainsKey(CFConditionKind.Controlled)
               && !TerminatingOrDeleted(controller)
            ? controller
            : uid;
    }

    public CFAlliance GetAlliance(EntityUid a, EntityUid b)
    {
        if (a != b)
        {
            a = Side(a);
            b = Side(b);
            if (a == b)
                return CFAlliance.Party;
        }

        if (a != b && _party.SameParty(a, b))
            return CFAlliance.Party;

        if (!TryComp(a, out CFFactionComponent? factionA) || !TryComp(b, out CFFactionComponent? factionB))
            return CFAlliance.Neutral;

        if (!_prototypes.TryIndex(factionA.Faction, out CFFactionPrototype? protoA)
            || !_prototypes.TryIndex(factionB.Faction, out CFFactionPrototype? protoB))
            return CFAlliance.Neutral;

        if (factionA.Faction == factionB.Faction)
            return protoA.Same;

        if (protoA.Party.Contains(factionB.Faction) || protoB.Party.Contains(factionA.Faction))
            return CFAlliance.Party;

        if (protoA.Opposition.Contains(factionB.Faction) || protoB.Opposition.Contains(factionA.Faction))
            return CFAlliance.Opposition;

        return CFAlliance.Neutral;
    }

    /// <summary>
    /// Drops party and neutral CF creatures from an NPC hostile query and adds opposition targets.
    /// Mobs with no CF faction keep the stock faction list.
    /// </summary>
    public void ApplyHostileQuery(EntityUid owner, float range, HashSet<EntityUid> entities)
    {
        if (!TryComp(owner, out CFFactionComponent? faction))
            return;

        _hostileRemove.Clear();
        foreach (var target in entities)
        {
            if (!HasComp<CFFactionComponent>(target))
                continue;

            if (GetAlliance(owner, target) != CFAlliance.Opposition || IsUndetected(target, owner))
                _hostileRemove.Add(target);
        }

        foreach (var target in _hostileRemove)
            entities.Remove(target);

        if (!_prototypes.TryIndex(faction.Faction, out CFFactionPrototype? proto) || proto.Opposition.Count == 0)
            return;

        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(owner).Coordinates, range))
        {
            if (other.Owner == owner)
                continue;

            if (TryComp(other.Owner, out MobStateComponent? state) && state.CurrentState == MobState.Dead)
                continue;

            if (GetAlliance(owner, other.Owner) == CFAlliance.Opposition && !IsUndetected(other.Owner, owner))
                entities.Add(other.Owner);
        }
    }

    /// <summary>An NPC has to find a creature that is undetected by it before it can target it. See 6b in the roadmap.</summary>
    private bool IsUndetected(EntityUid target, EntityUid observer)
    {
        return _stealth.Detection(target, observer) == CFDetection.Undetected;
    }
}
