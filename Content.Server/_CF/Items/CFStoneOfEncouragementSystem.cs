using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server.CF.Items;

/// <summary>Payton82341's Stone of Encouragement, CarpFinder PR #7. The stone speaks for itself.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class CFStoneOfEncouragementComponent : Component
{
    [DataField]
    public EntityUid? Holder;

    [DataField, AutoPausedField]
    public TimeSpan NextWhisper;
}

public sealed partial class CFStoneOfEncouragementSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnPickedUp(Entity<CFStoneOfEncouragementComponent> ent, ref GotEquippedHandEvent args)
    {
        ent.Comp.Holder = args.User;
        ent.Comp.NextWhisper = _timing.CurTime + Interval;
    }

    [SubscribeLocalEvent]
    private void OnPutAway(Entity<CFStoneOfEncouragementComponent> ent, ref GotUnequippedHandEvent args)
    {
        ent.Comp.Holder = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFStoneOfEncouragementComponent>();
        while (query.MoveNext(out var stone, out var comp))
        {
            if (comp.Holder is not { } holder || now < comp.NextWhisper)
                continue;

            if (!_hands.IsHolding(holder, stone))
            {
                comp.Holder = null;
                continue;
            }

            comp.NextWhisper = now + Interval;
            _chat.TrySendInGameICMessage(stone, Loc.GetString("cf-stone-of-encouragement-whisper"),
                InGameICChatType.Whisper, ChatTransmitRange.Normal, hideLog: true, ignoreActionBlocker: true);
        }
    }
}
