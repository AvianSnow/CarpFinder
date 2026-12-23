using Content.Server.CF.Outdoors;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;

namespace Content.Server.CF.Actions;

[RegisterComponent]
public sealed partial class CFObjectReadingSpentComponent : Component;

[RegisterComponent]
public sealed partial class CFSpiritAnswerComponent : Component
{
    public TimeSpan Due;
    public string Answer = "";
}

/// <summary>One emotional event per object. Names at the time of the incident survive later renames and deaths.</summary>
[RegisterComponent]
public sealed partial class CFObjectMemoryComponent : Component
{
    public TimeSpan When;
    public string? Attacker;
    public string Victim = "";
}

public sealed partial class CFObjectReadingSystem : EntitySystem
{
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CFOutdoorsSystem _outdoors = default!;

    private bool IsObject(EntityUid uid)
    {
        return (HasComp<ItemComponent>(uid) || Transform(uid).Anchored)
            && !HasComp<MobStateComponent>(uid) && !HasComp<CFCombatantComponent>(uid)
            && !HasComp<VirtualItemComponent>(uid);
    }

    [SubscribeLocalEvent]
    private void OnHurt(Entity<HandsComponent> victim, ref CFDamagedEvent args)
    {
        if (args.Amount <= 0)
            return;

        var attacker = args.Source;
        // A held object feels its owner's struggle. A fixture feels violence in its own space.
        foreach (var item in _hands.EnumerateHeld((victim.Owner, victim.Comp)))
            Remember(item);
        if (attacker != victim.Owner && HasComp<HandsComponent>(attacker))
        {
            foreach (var item in _hands.EnumerateHeld(attacker))
                Remember(item);
        }
        foreach (var fixture in _lookup.GetEntitiesInRange(victim, 0.4f, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (Transform(fixture).Anchored)
                Remember(fixture);
        }

        void Remember(EntityUid item)
        {
            if (!IsObject(item) || TerminatingOrDeleted(item))
                return;
            var memory = EnsureComp<CFObjectMemoryComponent>(item);
            memory.When = _timing.CurTime;
            memory.Attacker = Exists(attacker) && attacker != victim.Owner ? Name(attacker) : null;
            memory.Victim = Name(victim);
        }
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<TransformComponent> target, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanAsk(user, target))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-sprite-ask-victim"),
            Act = () => Ask(user, target, false),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-sprite-ask-attacker"),
            Act = () => Ask(user, target, true),
        });
    }

    private bool CanAsk(EntityUid user, EntityUid target)
    {
        return _features.HasDream(user, CFSpriteDream.ObjectReading)
            && !HasComp<CFObjectReadingSpentComponent>(user) && !HasComp<CFSpiritAnswerComponent>(user)
            && Exists(target) && IsObject(target) && _blocker.CanInteract(user, target)
            && _blocker.CanSpeak(user) && _interaction.InRangeUnobstructed(user, target, 1.5f);
    }

    public bool Ask(EntityUid user, EntityUid target, bool attacker)
    {
        if (!CanAsk(user, target))
            return false;

        var week = TimeSpan.FromDays(7) * (_outdoors.Clock()?.RealSecondsPerInGameSecond ?? 1f);
        string? person = null;
        if (TryComp(target, out CFObjectMemoryComponent? memory) && _timing.CurTime - memory.When <= week)
            person = attacker ? memory.Attacker : memory.Victim;

        EnsureComp<CFObjectReadingSpentComponent>(user);
        var answer = EnsureComp<CFSpiritAnswerComponent>(user);
        answer.Due = _timing.CurTime + TimeSpan.FromMinutes(1);
        answer.Answer = person == null
            ? Loc.GetString("cf-sprite-no-memory", ("object", Name(target)))
            : Loc.GetString(attacker ? "cf-sprite-attacker" : "cf-sprite-victim",
                ("object", Name(target)), ("name", person));
        _popup.PopupEntity(Loc.GetString("cf-sprite-wait"), user, user);
        return true;
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<CFSpiritAnswerComponent>();
        while (query.MoveNext(out var user, out var answer))
        {
            if (answer.Due > _timing.CurTime)
                continue;
            _popup.PopupEntity(answer.Answer, user, user);
            RemCompDeferred<CFSpiritAnswerComponent>(user);
        }
    }
}
