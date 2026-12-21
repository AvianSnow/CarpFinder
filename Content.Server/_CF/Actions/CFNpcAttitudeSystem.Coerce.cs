using Content.Server.CF.GOAP.Society;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Shop;
using Content.Shared.Verbs;

namespace Content.Server.CF.Actions;

public sealed partial class CFNpcAttitudeSystem
{
    [Dependency] private CFFightSystem _fight = default!;

    public int CoercionLimit(EntityUid user)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.GroupCoercion != true
            || !TryComp(user, out CFCombatantComponent? combat))
            return 1;

        return CFDefense.SkillRank(_prototypes, combat, "Intimidation") switch
        {
            CFProficiencyRank.Legendary => 50,
            CFProficiencyRank.Master => 25,
            CFProficiencyRank.Expert => 10,
            _ => 5,
        };
    }

    private bool CanCoerce(EntityUid user, EntityUid target, EntityUid contact)
    {
        if (_fight.IsFighting(user) || _fight.IsFighting(target) || Conversation(contact, user) is { Requested: true })
            return false;

        if (TryComp(contact, out CFShopkeeperComponent? keeper))
            return keeper.Markup > 100;

        return TryComp(contact, out CFGOAPTribeComponent? tribe)
            && _tribes.Stance(tribe, user) == CFTribeStance.Parley;
    }

    private void AddCoercion(EntityUid user, EntityUid target, EntityUid contact, GetVerbsEvent<InteractionVerb> args)
    {
        if (!CanCoerce(user, target, contact))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(HasComp<CFShopkeeperComponent>(contact)
                ? "cf-coerce-discount" : "cf-coerce-passage"),
            Act = () => StartGroup(user, target, coerce: true),
        });

        if (CoercionLimit(user) <= 1)
            return;

        var count = Listeners(user, target, coerce: true).Count;
        if (count > 1)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("cf-coerce-group", ("count", count)),
                Act = () => StartGroup(user, target, coerce: true, all: true),
            });
        }
    }

    private void ResolveCoercion(EntityUid user, EntityUid target, EntityUid contact, CFDegree result)
    {
        result = CoercionResult(user, target, result);
        var success = result.IsSuccess();
        var critical = result == CFDegree.CriticalFailure;
        var duration = CompOrNull<CFCombatOptionsComponent>(user)?.LastingCoercion == true
            ? ConversationTime * 2 : ConversationTime;

        TryComp(contact, out CFGOAPTribeComponent? tribe);
        if (success)
        {
            if (tribe != null)
            {
                _tribes.MakePeace((contact, tribe), user, duration);
                _popup.PopupEntity(Loc.GetString("cf-attitude-truce", ("minutes", duration.TotalMinutes)), target, user);
            }
            else
                GrantDiscount(user, target, 10, duration);
        }
        else
        {
            if (critical && tribe != null)
                _tribes.TrySetStance(tribe, user, CFTribeStance.Hostile);

            _popup.PopupEntity(Loc.GetString(critical ? "cf-coerce-hostile" : "cf-coerce-refused"), target, user);
        }

        // A round lasts one in-world day. A week of immunity outlasts this character.
        var prior = Attitude(user, target);
        EnsureComp<CFConversationComponent>(contact).Speakers[user] = new CFConversation
        {
            Requested = true,
            Attitude = critical ? CFNpcAttitude.Hostile : success ? prior : CFNpcAttitude.Unfriendly,
            CompliesUntil = success ? _timing.CurTime + duration : null,
            Until = critical ? TimeSpan.MaxValue : _timing.CurTime + ConversationTime + (success ? duration : TimeSpan.Zero),
        };
    }
}
