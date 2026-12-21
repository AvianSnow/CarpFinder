using System.Linq;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Shop;
using Content.Shared.DoAfter;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public (int Limit, int Modifier) GroupSize(EntityUid user)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.GroupImpression != true
            || !TryComp(user, out CFCombatantComponent? combat))
            return (5, -2);

        var limit = CFDefense.SkillRank(_prototypes, combat, "Diplomacy") switch
        {
            CFProficiencyRank.Legendary => 100,
            CFProficiencyRank.Master => 50,
            CFProficiencyRank.Expert => 20,
            _ => 10,
        };
        return (limit, 0);
    }

    /// <summary>The clicked listener comes first, then the closest available conversations.</summary>
    public List<EntityUid> Listeners(EntityUid user, EntityUid target)
    {
        var subjects = new List<EntityUid>();
        if (!CanTalk(user, target, out var first) || Conversation(first, user) != null)
            return subjects;

        subjects.Add(target);
        var contacts = new HashSet<EntityUid> { first };
        var limit = GroupSize(user).Limit;
        var here = _transform.GetMapCoordinates(user);
        var nearby = _lookup.GetEntitiesInRange<MobStateComponent>(here, 4f)
            .Where(other => HasComp<CFShopkeeperComponent>(other) || HasComp<CFGOAPSocialComponent>(other))
            .OrderBy(other => (_transform.GetMapCoordinates(other).Position - here.Position).LengthSquared());

        foreach (var other in nearby)
        {
            if (!CanTalk(user, other, out var contact) || Conversation(contact, user) != null || !contacts.Add(contact))
                continue;
            subjects.Add(other.Owner);
            if (subjects.Count >= limit)
                break;
        }

        return subjects;
    }

    public bool StartGroup(EntityUid user, EntityUid target)
    {
        var subjects = Listeners(user, target);
        if (subjects.Count < 2)
            return false;

        EnsureComp<CFSkillActionsComponent>(user);
        var ev = new CFGroupImpressDoAfterEvent();
        foreach (var listener in subjects)
            ev.Listeners.Add(GetNetEntity(listener));
        return BeginTalk(new DoAfterArgs(EntityManager, user, TalkSeconds, ev, user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }, target, subjects);
    }

    [SubscribeLocalEvent]
    private void OnGroup(Entity<CFSkillActionsComponent> ent, ref CFGroupImpressDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        var (limit, modifier) = GroupSize(ent);
        var subjects = new List<EntityUid>();
        var contacts = new List<EntityUid>();
        foreach (var id in args.Listeners)
        {
            if (!TryGetEntity(id, out var listener) || !CanTalk(ent, listener.Value, out var contact)
                || Conversation(contact, ent) != null || contacts.Contains(contact))
                continue;
            contacts.Add(contact);
            subjects.Add(listener.Value);
            if (subjects.Count >= limit)
                break;
        }

        if (subjects.Count == 0 || subjects[0] != target)
            return;

        var degrees = _conditions.RollGroupWill(ent, "Diplomacy", subjects, subjects.Count == 1 ? 0 : modifier);
        for (var i = 0; i < degrees.Count; i++)
            RecordImpression(ent, subjects[i], contacts[i], degrees[i], false);
    }
}
