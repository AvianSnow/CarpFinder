using System.Linq;
using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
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

    private bool CanListen(EntityUid user, EntityUid target, bool coerce, out EntityUid contact)
    {
        return CanTalk(user, target, out contact) && (coerce
            ? CanCoerce(user, target, contact)
            : Conversation(contact, user) == null);
    }

    /// <summary>The clicked listener comes first, then the closest available conversations.</summary>
    public List<EntityUid> Listeners(EntityUid user, EntityUid target, bool coerce = false, int? audienceLimit = null)
    {
        var subjects = new List<EntityUid>();
        if (!CanListen(user, target, coerce, out var first))
            return subjects;

        subjects.Add(target);
        var contacts = new HashSet<EntityUid> { first };
        var limit = audienceLimit ?? (coerce ? CoercionLimit(user) : GroupSize(user).Limit);
        if (limit == 1)
            return subjects;

        var here = _transform.GetMapCoordinates(user);
        var nearby = _lookup.GetEntitiesInRange<MobStateComponent>(here, 4f)
            .Where(other => HasComp<CFShopkeeperComponent>(other) || HasComp<CFGOAPSocialComponent>(other))
            .OrderBy(other => (_transform.GetMapCoordinates(other).Position - here.Position).LengthSquared());

        foreach (var other in nearby)
        {
            if (!CanListen(user, other, coerce, out var contact) || !contacts.Add(contact))
                continue;
            subjects.Add(other.Owner);
            if (subjects.Count >= limit)
                break;
        }

        return subjects;
    }

    public bool StartGroup(EntityUid user, EntityUid target, bool coerce = false, bool all = false)
    {
        var subjects = Listeners(user, target, coerce);
        if (subjects.Count == 0 || ((!coerce || all) && subjects.Count < 2))
            return false;

        if (coerce && !all && subjects.Count > 1)
            subjects.RemoveRange(1, subjects.Count - 1);

        var time = coerce && CompOrNull<CFCombatOptionsComponent>(user)?.QuickCoercion == true
            ? (float) CFBonusSystem.Round.TotalSeconds : TalkSeconds;

        EnsureComp<CFSkillActionsComponent>(user);
        var ev = new CFConversationDoAfterEvent { Coerce = coerce };
        foreach (var listener in subjects)
            ev.Listeners.Add(GetNetEntity(listener));
        return BeginTalk(new DoAfterArgs(EntityManager, user, time, ev, user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 4f,
        }, target, subjects);
    }

    [SubscribeLocalEvent]
    private void OnGroup(Entity<CFSkillActionsComponent> ent, ref CFConversationDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        var performing = args.PerformanceMinutes > 0;
        if (performing && CompOrNull<CFCombatOptionsComponent>(ent)?.ImpressivePerformance != true)
            return;
        var (limit, modifier) = args.Coerce ? (CoercionLimit(ent), 0) : GroupSize(ent);
        if (performing && args.PerformanceMinutes > 1)
            (limit, modifier) = (PerformanceLimit(args.PerformanceMinutes), 0);
        var subjects = new List<EntityUid>();
        var contacts = new List<EntityUid>();
        foreach (var id in args.Listeners)
        {
            if (!TryGetEntity(id, out var listener) || !CanHearPresentation(ent, listener.Value, args, out var contact)
                || contacts.Contains(contact))
                continue;
            contacts.Add(contact);
            subjects.Add(listener.Value);
            if (subjects.Count >= limit)
                break;
        }

        if (subjects.Count == 0 || subjects[0] != target)
            return;

        var skill = args.Coerce ? "Intimidation" : performing ? "Performance" : "Diplomacy";
        var degrees = _conditions.RollGroupWill(ent, skill, subjects, subjects.Count == 1 ? 0 : modifier,
            args.Coerce ? null : listener => ImpressionBonus(ent, listener, skill));
        for (var i = 0; i < degrees.Count; i++)
        {
            if (args.Coerce)
                ResolveCoercion(ent, subjects[i], contacts[i], degrees[i]);
            else
                RecordImpression(ent, subjects[i], contacts[i], degrees[i], false);
        }
    }
}
