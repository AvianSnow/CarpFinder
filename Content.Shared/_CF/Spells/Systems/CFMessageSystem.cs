using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Effects;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Spells;

[RegisterComponent]
public sealed partial class CFMessageSpellComponent : Component;

[RegisterComponent]
public sealed partial class CFMessageLinkComponent : Component
{
    public EntityUid Target;
    public TimeSpan Expires;
    public TimeSpan FreeAt;
    public bool Reply;
    public float Range;
}

public sealed partial class CFMessageEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFMessageSystem>().Begin(args.User, target);
    }
}

/// <summary>One utterance and one answer. A reply is free on the next six-second turn.</summary>
public sealed partial class CFMessageSystem : EntitySystem
{
    public static bool TryReadLine(string line, out string text)
    {
        text = string.Empty;
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith(Content.Shared.Chat.SharedChatSystem.LocalPrefix))
            trimmed = trimmed[1..].TrimStart();
        if (!trimmed.StartsWith("!msg", StringComparison.OrdinalIgnoreCase)
            || trimmed.Length > 4 && !char.IsWhiteSpace(trimmed[4]))
            return false;

        text = trimmed[4..].Trim();
        return true;
    }

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFStealthSystem _stealth = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private float Range(EntityUid caster)
        => CFCasting.CantripRank(CompOrNull<CFCombatantComponent>(caster)?.Level ?? 1) >= 3 ? 100f : 24f;

    public bool CanSend(EntityUid caster, EntityUid target)
        => caster != target && _interaction.InRangeUnobstructed(caster, target, Range(caster))
            && !_conditions.Deafened(target);

    public void Begin(EntityUid caster, EntityUid target)
    {
        var link = EnsureComp<CFMessageLinkComponent>(caster);
        link.Target = target;
        link.Expires = _timing.CurTime + TimeSpan.FromSeconds(30);
        link.Range = Range(caster);
        link.Reply = false;
        _popup.PopupEntity(Loc.GetString("cf-message-prompt"), caster, caster);
    }

    public bool TrySend(EntityUid speaker, out EntityUid listener)
    {
        listener = default;
        if (!TryComp(speaker, out CFMessageLinkComponent? link) || link.Expires <= _timing.CurTime
            || TerminatingOrDeleted(link.Target) || !_mobs.IsAlive(link.Target) || !_mobs.IsAlive(speaker)
            || _conditions.Incapacitated(speaker) || _conditions.Deafened(link.Target)
            || !_interaction.InRangeUnobstructed(speaker, link.Target, link.Range))
            return false;

        if (link.Reply)
        {
            if (_conditions.Has(speaker, CFConditionKind.Blinded) || _stealth.IsUnseenBy(link.Target, speaker))
                return false;
            if (_timing.CurTime < link.FreeAt)
            {
                if (!TryComp(speaker, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted))
                    return false;
                CFReactions.Spend(options, CFReactions.Granted);
                Dirty(speaker, options);
            }
        }
        // Never redirect a line the recipient is already composing for someone else.
        else if (!TryComp(link.Target, out CFMessageLinkComponent? pending) || pending.Expires <= _timing.CurTime)
        {
            var reply = EnsureComp<CFMessageLinkComponent>(link.Target);
            reply.Target = speaker;
            reply.Range = link.Range;
            reply.Reply = true;
            reply.FreeAt = _timing.CurTime + TimeSpan.FromSeconds(6);
            reply.Expires = reply.FreeAt + TimeSpan.FromSeconds(6);
            _popup.PopupEntity(Loc.GetString("cf-message-reply"), link.Target, link.Target);
        }

        listener = link.Target;
        RemComp<CFMessageLinkComponent>(speaker);
        return true;
    }
}
