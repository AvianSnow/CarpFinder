using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.CF.Character;
using Content.Server.CF.Items;
using Content.Server.Chat.Managers;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CF.Alchemy;

/// <summary>
/// Potions and oils that go on working (<see cref="CFDraughtComponent"/>), and the small ones with a rule of their own: a
/// patch, a bottled memory, and fast healing that waits for a wound.
/// </summary>
public sealed partial class CFDraughtSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> Potion = "CFPotion";

    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFAlchemicalItemSystem _alchemy = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFSizeSystem _sizes = default!;
    [Dependency] private CFVfxSystem _vfx = default!;
    [Dependency] private CFWornMagicSystem _worn = default!;
    [Dependency] private QuickDialogSystem _dialogs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    #region Giving and ending

    [SubscribeLocalEvent]
    private void OnRequest(ref CFDraughtRequestEvent args)
    {
        Give(args.Drinker, args.Draught);
    }

    public EntityUid? Give(EntityUid drinker, EntProtoId prototype)
    {
        if (TerminatingOrDeleted(drinker))
            return null;

        var draught = Spawn(prototype);
        if (Put(drinker, draught))
            return draught;

        QueueDel(draught);
        return null;
    }

    /// <summary>Puts a draught to work on a creature, in place of any of the same family.</summary>
    public bool Put(EntityUid drinker, EntityUid uid)
    {
        if (!TryComp(uid, out CFDraughtComponent? draught) || !TryComp(uid, out CFWornMagicComponent? magic))
            return false;

        if (Find(drinker, FamilyOf(uid, draught)) is { } old)
            End(old, quiet: true);

        var inside = _containers.EnsureContainer<Container>(drinker, CFDraughtComponent.Container);
        inside.OccludesLight = false;
        if (!_containers.Insert(uid, inside, force: true))
            return false;

        draught.Drinker = drinker;
        draught.Until = draught.Seconds > 0f ? _timing.CurTime + TimeSpan.FromSeconds(draught.Seconds) : TimeSpan.Zero;
        Resize(drinker, draught);
        _worn.Start((uid, magic), drinker);
        while (magic.ActionEntities.Count < magic.Actions.Count)
        {
            EntityUid? action = null;
            _actions.AddAction(drinker, ref action, magic.Actions[magic.ActionEntities.Count].Id, uid);
            magic.ActionEntities.Add(action);
        }

        _vfx.Targeted(drinker, uid);
        if (draught.Begins is { } text)
            _popup.PopupEntity(Loc.GetString(text), drinker, drinker, PopupType.Medium);

        RunOn(drinker, uid, draught.OnBegin);
        return true;
    }

    private string FamilyOf(EntityUid uid, CFDraughtComponent draught)
    {
        return draught.Family.Length > 0 ? draught.Family : MetaData(uid).EntityPrototype?.ID ?? string.Empty;
    }

    /// <summary>The draught of this family at work in a creature.</summary>
    public EntityUid? Find(EntityUid drinker, string family)
    {
        if (!_containers.TryGetContainer(drinker, CFDraughtComponent.Container, out var inside))
            return null;

        foreach (var uid in inside.ContainedEntities)
        {
            if (TryComp(uid, out CFDraughtComponent? draught) && draught.Drinker == drinker && FamilyOf(uid, draught) == family)
                return uid;
        }

        return null;
    }

    /// <summary>It stops working now. The entity goes at the end of the tick, as one of its own actions may be what ended it.</summary>
    public void End(EntityUid uid, bool quiet = false)
    {
        if (!TryComp(uid, out CFDraughtComponent? draught) || draught.Drinker is not { } drinker)
            return;

        draught.Drinker = null;
        if (TryComp(uid, out CFWornMagicComponent? magic))
        {
            _worn.Stop((uid, magic));
            if (!TerminatingOrDeleted(drinker))
            {
                foreach (var action in magic.ActionEntities)
                {
                    _actions.RemoveAction(drinker, action);
                }
            }
        }

        QueueDel(uid);
        if (TerminatingOrDeleted(drinker))
            return;

        if (draught.SizeBefore is { } before && TryComp(drinker, out CFCombatantComponent? combat) && combat.Size == draught.Size)
        {
            _sizes.SetSize(drinker, combat, before);
            var body = EnsureComp<CFBodySizeComponent>(drinker);
            body.Height = draught.HeightBefore;
            body.Width = draught.WidthBefore;
            Dirty(drinker, body);
        }

        RunOn(drinker, uid, draught.OnEnd);
        if (!quiet && draught.Ends is { } text)
            _popup.PopupEntity(Loc.GetString(text, ("name", Name(uid))), drinker, drinker);
    }

    private void Resize(EntityUid drinker, CFDraughtComponent draught)
    {
        if (draught.Size is not { } size || !TryComp(drinker, out CFCombatantComponent? combat) || combat.Size <= size)
            return;

        draught.SizeBefore = combat.Size;
        if (TryComp(drinker, out CFBodySizeComponent? body))
        {
            draught.HeightBefore = body.Height;
            draught.WidthBefore = body.Width;
        }

        _sizes.SetSize(drinker, combat, size, scaleSprite: true);
    }

    private void RunOn(EntityUid drinker, EntityUid source, List<CFEffect> effects)
    {
        if (effects.Count > 0)
            _effects.Run(effects, _effects.BuildArgs(source, drinker, drinker, Transform(drinker).Coordinates, null, out _));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFDraughtComponent>();
        while (query.MoveNext(out var uid, out var draught))
        {
            if (draught.Drinker != null && draught.Until != TimeSpan.Zero && now >= draught.Until)
                End(uid);
        }
    }

    [SubscribeLocalEvent]
    private void OnDismissed(Entity<CFEndsDraughtComponent> action, ref ActionPerformedEvent args)
    {
        if (CFWornMagicComponent.ItemOf(EntityManager, action) is { } draught)
            End(draught);
    }

    /// <summary>A character sent back to level 1 has a new body's numbers, and nothing of the old one's in it.</summary>
    [SubscribeLocalEvent]
    private void OnReset(ref CFCharacterResetEvent args)
    {
        if (!_containers.TryGetContainer(args.Mob, CFDraughtComponent.Container, out var inside))
            return;

        foreach (var uid in new List<EntityUid>(inside.ContainedEntities))
        {
            End(uid, quiet: true);
        }
    }

    #endregion

    #region Life-boosting oil and truth

    [SubscribeLocalEvent]
    private void OnWounded(Entity<CFLifeBoostComponent> ent, ref CFDamagedEvent args)
    {
        if (args.Amount <= 0)
            return;

        var heal = new CFFastHealingEffect { Amount = ent.Comp.Amount, HeightenAmount = 0, DurationSeconds = ent.Comp.Seconds };
        heal.Apply(EntityManager, new CFEffectArgs { User = ent, Source = ent, Target = ent });
        _popup.PopupEntity(Loc.GetString("cf-oil-life-boost"), ent, ent, PopupType.Medium);
        _vfx.Healing(ent);
        if (Find(ent, "life-boosting") is { } oil)
            End(oil, quiet: true);
    }

    [SubscribeLocalEvent]
    private void OnExamineTruthful(Entity<CFTruthfulComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("cf-draught-truthful-examine"));
    }

    #endregion

    #region Shared memories

    [SubscribeLocalEvent]
    private void OnMemoryVerbs(Entity<CFMemoryPotionComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || args.Hands == null || Transform(ent).ParentUid != args.User || !TryComp(args.User, out ActorComponent? actor))
            return;

        var user = args.User;
        var player = actor.PlayerSession;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("cf-memory-verb"),
            Act = () => _dialogs.OpenDialog<LongString>(player, Loc.GetString("cf-memory-title"), Loc.GetString("cf-memory-prompt"),
                text => TryRemember(user, ent, text)),
        });
    }

    /// <summary>The answer comes from a client, and perhaps long after the bottle has left its hands.</summary>
    public bool TryRemember(EntityUid user, Entity<CFMemoryPotionComponent> bottle, string text)
    {
        text = text.Trim();
        if (TerminatingOrDeleted(bottle) || TerminatingOrDeleted(user) || text.Length == 0 || Transform(bottle).ParentUid != user)
            return false;

        if (text.Length > CFMemoryPotionComponent.MaxLength)
            text = text.Substring(0, CFMemoryPotionComponent.MaxLength);

        bottle.Comp.Memory = text;
        _log.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(user):player} put a memory in {ToPrettyString(bottle):entity}: {text}");
        _popup.PopupEntity(Loc.GetString("cf-memory-kept"), user, user);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnExamineMemory(Entity<CFMemoryPotionComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Memory.Length > 0 ? "cf-memory-examine-full" : "cf-memory-examine-empty"));
    }

    [SubscribeLocalEvent]
    private void OnRecall(ref CFMemoryRequestEvent args)
    {
        if (!TryComp(args.Bottle, out CFMemoryPotionComponent? bottle))
            return;

        var drinker = args.Drinker;
        if (bottle.Memory.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-memory-nothing"), drinker, drinker);
            return;
        }

        _popup.PopupEntity(Loc.GetString("cf-memory-recalled"), drinker, drinker, PopupType.Medium);
        if (TryComp(drinker, out ActorComponent? actor))
            _chat.DispatchServerMessage(actor.PlayerSession, Loc.GetString("cf-memory-text", ("memory", bottle.Memory)));
    }

    #endregion

    #region Potion patch

    [SubscribeLocalEvent]
    private void OnFill(Entity<CFPotionPatchComponent> patch, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tags.HasTag(args.Used, Potion) || !HasComp<CFAlchemicalItemComponent>(args.Used))
            return;

        args.Handled = true;
        TryFill(args.User, patch, args.Used);
    }

    public bool TryFill(EntityUid user, Entity<CFPotionPatchComponent> patch, EntityUid potion)
    {
        var slot = _containers.EnsureContainer<ContainerSlot>(patch, CFPotionPatchComponent.Container);
        var refusal = slot.ContainedEntity != null ? "cf-patch-full"
            : (CompOrNull<CFItemComponent>(potion)?.Level ?? 0) > patch.Comp.MaxLevel ? "cf-patch-too-strong"
            : null;
        if (refusal == null && _containers.Insert(potion, slot))
            refusal = "cf-patch-filled";

        if (refusal != null)
            _popup.PopupEntity(Loc.GetString(refusal), user, user);

        return refusal == "cf-patch-filled";
    }

    [SubscribeLocalEvent]
    private void OnStick(Entity<CFPotionPatchComponent> patch, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_containers.TryGetContainer(patch, CFPotionPatchComponent.Container, out var slot) || slot.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cf-patch-empty"), args.User, args.User);
            return;
        }

        Put(args.User, patch);
    }

    [SubscribeLocalEvent]
    private void OnPatchUsed(ref CFPatchRequestEvent args)
    {
        if (!_containers.TryGetContainer(args.Patch, CFPotionPatchComponent.Container, out var slot) || slot.ContainedEntities.Count == 0)
            return;

        var potion = slot.ContainedEntities[0];
        if (TryComp(potion, out CFAlchemicalItemComponent? item))
            _alchemy.Inject((potion, item), args.User);

        End(args.Patch, quiet: true);
    }

    #endregion
}
