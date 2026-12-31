using System.Linq;
using Content.Server.CF.Adventure;
using Content.Server.CF.Airship;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Quests;
using Content.Shared.Verbs;
using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    public readonly record struct Destination(string Name, int Level, CFAdventureSitePrototype? Site, string? Description);

    /// <summary>A rift on this floor, then the ship's current voyage on any floor.
    /// At home the navigator's destinations have no physical coordinates. Prefer an accepted quest,
    /// then the closest level the party could sail to.</summary>
    public Destination? NearbyAdventure(EntityUid user)
    {
        if (!TryComp(user, out CFCombatantComponent? combat) || Transform(user).MapUid is not { } map)
            return null;

        var here = _transform.GetWorldPosition(user);
        var best = float.PositiveInfinity;
        Destination? closest = null;
        var rifts = EntityQueryEnumerator<CFAdventureRiftComponent, TransformComponent>();
        while (rifts.MoveNext(out var uid, out var rift, out var xform))
        {
            if (xform.MapUid != map || rift.Opening)
                continue;
            var distance = (_transform.GetWorldPosition(uid) - here).LengthSquared();
            if (distance >= best)
                continue;
            best = distance;
            closest = new Destination(Name(uid), combat.Level, _prototypes.Index(rift.Site), null);
        }

        if (closest != null)
            return closest;
        if (EntityManager.System<CFAirshipNavigatorSystem>().TryGetNavigatorAt(map, out var ship)
            && ship.Comp.Adventure is { } current)
            return Describe(_prototypes.Index(current));

        var quests = new HashSet<ProtoId<CFAdventurePrototype>>();
        var boards = EntityQueryEnumerator<CFQuestBoardComponent>();
        while (boards.MoveNext(out _, out var board))
        {
            foreach (var entry in board.Quests)
            {
                if (entry.Taker == user && _prototypes.Index(entry.Quest).Adventure is { } destination)
                    quests.Add(destination);
            }
        }

        var nearest = _prototypes.EnumeratePrototypes<CFAdventurePrototype>()
            .OrderByDescending(a => quests.Contains(a.ID))
            .ThenBy(a => Math.Abs(a.Level - combat.Level))
            .ThenBy(a => a.ID, StringComparer.Ordinal)
            .FirstOrDefault();
        return nearest == null ? null : Describe(nearest);
    }

    private Destination Describe(CFAdventurePrototype adventure)
    {
        var site = adventure.Site;
        if (site == null && adventure.Planet is { } planet)
            site = _prototypes.Index(planet).Site;
        return new Destination(Loc.GetString(adventure.Name), adventure.Level,
            site is { } id ? _prototypes.Index(id) : null, Loc.GetString(adventure.Description));
    }

    public float GatherSeconds(EntityUid user)
    {
        return CompOrNull<CFCombatOptionsComponent>(user)?.Hobnobber == true ? TalkSeconds : TalkSeconds * 2;
    }

    private bool CanGather(EntityUid user, EntityUid target, out CFConversation? conversation)
    {
        conversation = null;
        if (_fight.IsFighting(user) || _fight.IsFighting(target) || !CanTalk(user, target, out var contact))
            return false;
        conversation = Conversation(contact, user);
        return conversation is { Gathered: false } && (conversation.DisguiseBelieved || conversation.Attitude >= CFNpcAttitude.Friendly);
    }

    private void AddGather(EntityUid user, EntityUid target, GetVerbsEvent<InteractionVerb> args)
    {
        if (CanGather(user, target, out _))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-gather-verb"),
                Act = () => StartGather(user, target),
            });
        }
    }

    public bool StartGather(EntityUid user, EntityUid target)
    {
        if (!CanGather(user, target, out _))
            return false;
        EnsureComp<CFSkillActionsComponent>(user);
        return BeginTalk(new DoAfterArgs(EntityManager, user, GatherSeconds(user),
            new CFGatherDoAfterEvent(), user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }, target);
    }

    [SubscribeLocalEvent]
    private void OnGather(Entity<CFSkillActionsComponent> ent, ref CFGatherDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target
            || !CanGather(ent, target, out var conversation) || conversation == null)
            return;
        args.Handled = true;
        if (NearbyAdventure(ent) is not { } destination)
        {
            _popup.PopupEntity(Loc.GetString("cf-gather-nothing"), target, ent);
            return;
        }

        conversation.Gathered = true;
        var skill = GatherSkill(ent, out var ability);
        var roll = _conditions.RollSkillAgainst(ent, skill, ability, 15, out _, secret: true);
        var result = GatherResult(ent, roll);
        var hint = result == CFDegree.CriticalFailure && SpotsFalseLead(ent, target)
            ? Loc.GetString("cf-gather-inconsistent")
            : AdventureHint(destination, result);
        _popup.PopupEntity(hint, target, ent, PopupType.Large);
    }

    /// <summary>Diplomacy, or Society with Streetwise when the character is better at it.</summary>
    public string GatherSkill(EntityUid user, out CFAbility ability)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.Streetwise == true
            && _conditions.SkillCheckModifier(user, "Society", CFAbility.Intelligence)
            > _conditions.SkillCheckModifier(user, "Diplomacy", CFAbility.Charisma))
        {
            ability = CFAbility.Intelligence;
            return "Society";
        }

        ability = CFAbility.Charisma;
        return "Diplomacy";
    }

    /// <summary>A dubious story can be questioned, but exposing it does not supply the true answer.</summary>
    public bool SpotsFalseLead(EntityUid user, EntityUid storyteller)
    {
        var dc = LieDc(user);
        if (dc <= _conditions.PerceptionDc(user) || !CanTalk(user, storyteller, out _))
            return false;

        return !_conditions.RollSkillAgainst(storyteller, "Deception", CFAbility.Charisma, dc, out _, secret: true).IsSuccess();
    }

    public CFDegree GatherResult(EntityUid user, CFDegree result)
    {
        if (result == CFDegree.CriticalFailure && CompOrNull<CFCombatOptionsComponent>(user)?.Hobnobber == true
            && TryComp(user, out CFCombatantComponent? combat)
            && CFDefense.SkillRank(_prototypes, combat, "Diplomacy") >= CFProficiencyRank.Master)
            return CFDegree.Failure;

        return result;
    }

    /// <summary>Report possibilities from the site's own pools. Do not generate a map or roll its encounters.</summary>
    public string AdventureHint(Destination destination, CFDegree degree)
    {
        if (degree == CFDegree.Failure)
            return Loc.GetString("cf-gather-nothing");
        if (degree == CFDegree.CriticalFailure)
            return Loc.GetString("cf-gather-false", ("name", destination.Name));

        var details = new List<string>();
        var site = destination.Site;
        if (site != null)
        {
            var sites = EntityManager.System<CFAdventureSiteSystem>();
            var threat = CFEncounterRules.Hardest(site.Encounters);
            if (threat >= 0)
            {
                var hardest = site.Encounters[threat];
                var cap = CFEncounterRules.MaxRelative(hardest, destination.Level);
                var budget = CFEncounterRules.Budget(hardest, CFEncounterRules.BaseParty);
                var count = degree == CFDegree.CriticalSuccess ? 2 : 1;
                foreach (var id in sites.CreaturesFor(site))
                {
                    var prototype = _prototypes.Index(id);
                    if (!prototype.TryComp(out CFCombatantComponent? combat, Factory)
                        || combat.Level - destination.Level > cap
                        || !CFEncounterRules.TryCost(combat.Level, destination.Level, false, out var xp)
                        || xp > budget)
                        continue;
                    details.Add(Loc.GetString("cf-gather-monster", ("monster", prototype.Name)));
                    if (--count == 0)
                        break;
                }
            }

            var hazards = sites.HazardsFor(site, destination.Level);
            if (site.HazardCount > 0 && hazards.Count > 0)
                details.Add(Loc.GetString("cf-gather-hazard", ("hazard", _prototypes.Index(hazards[0]).Name)));
            else if (site.Roofed)
                details.Add(Loc.GetString("cf-gather-dark"));
        }

        if (details.Count == 0 && destination.Description is { } description)
            details.Add(description);
        return details.Count == 0 ? Loc.GetString("cf-gather-nothing")
            : Loc.GetString("cf-gather-hint", ("name", destination.Name), ("hint", string.Join(" ", details)));
    }
}
