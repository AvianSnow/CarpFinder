using System.Linq;
using Content.Shared.Actions;
using Content.Shared.CF.Actions;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Combat;

/// <summary>What a monster's own action button does. The system of the feature it belongs to answers for it.</summary>
public enum CFMonsterButton : byte
{
    /// <summary>Makes one of <see cref="CFMonsterAttacksComponent.Attacks"/> the next Strike.</summary>
    Attack,

    /// <summary>The creature's <see cref="CFBeastTechnique"/>.</summary>
    Technique,

    /// <summary>Grab with the next hit that can.</summary>
    GrabOnHit,

    HydraBite,
    HydraFocused,
    HydraStorm,
    ShapeHybrid,
    ShapeHuman,
    ShapeWolf,
    BattleCry,

    /// <summary>A swarm's bites or a troop's onslaught.</summary>
    FormationAttack,

    /// <summary>Keeps a troop's onslaught to one action.</summary>
    FormationOneAction,
    FormUp,
    Scamper,
    Moan,
}

/// <summary>On the action. Which button it is, and for an attack which one in the creature's list.</summary>
[RegisterComponent]
public sealed partial class CFMonsterButtonComponent : Component
{
    [DataField(required: true)]
    public CFMonsterButton Button;

    [DataField]
    public int Index;
}

/// <summary>On a monster with a player in it: the buttons it was given. They go when the player does.</summary>
[RegisterComponent, Access(typeof(CFMonsterButtonSystem))]
public sealed partial class CFMonsterButtonsComponent : Component
{
    public readonly List<EntityUid> Actions = new();
}

/// <summary>One button a feature offers. Name and description replace the prototype's when they are set.</summary>
public readonly record struct CFMonsterButtonOffer(EntProtoId Action, int Index = 0, string? Name = null, string? Description = null);

/// <summary>Raised on a monster as a player takes its body. Each feature adds its buttons.</summary>
[ByRefEvent]
public readonly record struct CFGetMonsterButtonsEvent(List<CFMonsterButtonOffer> Buttons);

/// <summary>Raised on a monster to ask how a button should look now.</summary>
[ByRefEvent]
public record struct CFMonsterButtonStateEvent(CFMonsterButton Button, int Index, bool Toggled = false, bool Enabled = true);

/// <summary>Raised on a monster when its player presses a button. The feature pays for it and sets <c>Done</c>.</summary>
[ByRefEvent]
public record struct CFMonsterButtonPressedEvent(CFMonsterButton Button, int Index, bool Done = false);

/// <summary>
/// Action buttons for what a player in a monster's body chooses: its Strikes, charges, shapes. A new feature handles
/// the three events above on its own component and adds a <see cref="CFMonsterButton"/> and an action prototype in
/// <c>Actions/monster_buttons.yml</c>. A creature with no player in it has none of these.
/// </summary>
public sealed partial class CFMonsterButtonSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(0.25);
    private TimeSpan _nextRefresh;

    [SubscribeLocalEvent]
    private void OnAttached(PlayerAttachedEvent args)
    {
        if (_net.IsServer)
            Give(args.Entity);
    }

    [SubscribeLocalEvent]
    private void OnDetached(PlayerDetachedEvent args)
    {
        if (_net.IsServer)
            Take(args.Entity);
    }

    /// <summary>Gives the creature every button its features offer, in place of any it had.</summary>
    public void Give(EntityUid monster)
    {
        Take(monster);
        var offer = new CFGetMonsterButtonsEvent(new List<CFMonsterButtonOffer>());
        RaiseLocalEvent(monster, ref offer);
        if (offer.Buttons.Count == 0)
            return;

        var buttons = EnsureComp<CFMonsterButtonsComponent>(monster);
        // The Strikes, which alone carry a name of their own, come first and so take the first number keys.
        foreach (var button in offer.Buttons.OrderByDescending(button => button.Name != null))
        {
            if (_actions.AddAction(monster, button.Action) is not { } action)
                continue;

            Comp<CFMonsterButtonComponent>(action).Index = button.Index;
            if (button.Name != null)
                _meta.SetEntityName(action, button.Name);
            if (button.Description != null)
                _meta.SetEntityDescription(action, button.Description);
            buttons.Actions.Add(action);
        }

        Refresh((monster, buttons));
    }

    public void Take(EntityUid monster)
    {
        if (TerminatingOrDeleted(monster) || !TryComp(monster, out CFMonsterButtonsComponent? buttons))
            return;

        // The prototypes are temporary actions, so removing one deletes it.
        foreach (var action in buttons.Actions)
        {
            if (!TerminatingOrDeleted(action))
                _actions.RemoveAction(monster, action);
        }

        RemComp<CFMonsterButtonsComponent>(monster);
    }

    /// <summary>Lights the chosen buttons and greys those that cannot be used now.</summary>
    public void Refresh(Entity<CFMonsterButtonsComponent> monster)
    {
        foreach (var action in monster.Comp.Actions)
        {
            if (!TryComp(action, out CFMonsterButtonComponent? button))
                continue;

            var state = new CFMonsterButtonStateEvent(button.Button, button.Index);
            RaiseLocalEvent(monster, ref state);
            _actions.SetToggled(action, state.Toggled);
            _actions.SetEnabled(action, state.Enabled);
        }
    }

    [SubscribeLocalEvent]
    private void OnPressed(Entity<CFMonsterButtonComponent> action, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_net.IsServer)
            return;

        var user = args.Performer;
        var pressed = new CFMonsterButtonPressedEvent(action.Comp.Button, action.Comp.Index);
        RaiseLocalEvent(user, ref pressed);
        if (!pressed.Done)
            _popup.PopupEntity(Loc.GetString("cf-monster-button-refused"), user, user);

        if (TryComp(user, out CFMonsterButtonsComponent? buttons))
            Refresh((user, buttons));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer || _timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshEvery;
        var query = EntityQueryEnumerator<CFMonsterButtonsComponent>();
        while (query.MoveNext(out var uid, out var buttons))
            Refresh((uid, buttons));
    }
}
