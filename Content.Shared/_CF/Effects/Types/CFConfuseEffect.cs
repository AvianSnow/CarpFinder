using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>The initial Will save chooses whether another save is possible each round.</summary>
public sealed partial class CFConfuseEffect : CFEffect
{
    [DataField] public bool RepeatSave;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFConfusionSpellSystem>().Begin(args, target, RepeatSave);
    }
}

[RegisterComponent]
public sealed partial class CFConfusionSpellComponent : Component
{
    public EntityUid Caster;
    public EntityUid? Dismiss;
    public int Dc;
    public TimeSpan NextSave;
    public HashSet<ProtoId<CFTraitPrototype>> Traits = new();
}

[RegisterComponent]
public sealed partial class CFDismissConfusionActionComponent : Component
{
    public EntityUid Target;
}

public sealed partial class CFConfusionSpellSystem : EntitySystem
{
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFCounteractSystem _counteract = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    private static readonly EntProtoId Dismiss = "CFActDismissConfusion";
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(6);

    public void Begin(CFEffectArgs args, EntityUid target, bool repeat)
    {
        if (!_net.IsServer)
            return;

        _conditions.ApplyCondition(target, CFConditionKind.Confused, 1, 60f, args.User, args.Dc);
        if (!_conditions.IsConfused(target))
            return;

        _counteract.Note(args, target, 60f, CFConditionKind.Confused);
        var spell = EnsureComp<CFConfusionSpellComponent>(target);
        if (spell.Caster != args.User)
        {
            _actions.RemoveAction(spell.Dismiss);
            spell.Dismiss = null;
        }
        spell.Caster = args.User;
        spell.Dc = args.Dc;
        spell.NextSave = repeat ? _timing.CurTime + Round : TimeSpan.MaxValue;
        spell.Traits = new(args.Traits);

        if (!Exists(spell.Dismiss))
            _actions.AddAction(args.User, ref spell.Dismiss, Dismiss);
        if (TryComp(spell.Dismiss, out CFDismissConfusionActionComponent? action))
            action.Target = target;
    }

    [SubscribeLocalEvent]
    private void OnDismiss(Entity<CFDismissConfusionActionComponent> ent, ref CFActivityInstantEvent args)
    {
        if (!_net.IsServer || args.Handled || !TryComp(ent.Comp.Target, out CFConfusionSpellComponent? spell)
            || spell.Caster != args.Performer || spell.Dismiss != ent.Owner || !_conditions.IsConfused(ent.Comp.Target))
            return;

        args.Handled = _conditions.EndCondition(ent.Comp.Target, CFConditionKind.Confused);
    }

    [SubscribeLocalEvent]
    private void OnEnd(Entity<CFConfusionSpellComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer && !TerminatingOrDeleted(ent.Comp.Caster) && Exists(ent.Comp.Dismiss))
            _actions.RemoveAction(ent.Comp.Dismiss);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFConfusionSpellComponent>();
        while (query.MoveNext(out var uid, out var spell))
        {
            if (!_conditions.IsConfused(uid))
            {
                RemCompDeferred<CFConfusionSpellComponent>(uid);
                continue;
            }

            if (now < spell.NextSave)
                continue;

            spell.NextSave = now + Round;
            var degree = _conditions.RollDefense(uid, CFDefenseType.Will, spell.Dc, out _, spell.Traits);
            if (degree is CFDegree.Success or CFDegree.CriticalSuccess)
                _conditions.EndCondition(uid, CFConditionKind.Confused);
        }
    }
}
