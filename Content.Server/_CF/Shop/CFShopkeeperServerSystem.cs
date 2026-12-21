using Content.Server.Chat.Systems;
using Content.Server.CF.GOAP;
using Content.Server.Station.Systems;
using Content.Shared.Body;
using Content.Shared.CF.Shop;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CF.Shop;

/// <summary>
/// The shopkeeper who stands in for a merchant. While no merchant is playing, one stands on each station's merchant
/// spawn point and sells the merchant's shop at a markup. When a merchant joins, they say goodbye and vanish in smoke.
/// When the merchant leaves the game, dies or ghosts, the shopkeeper comes back after a while. They say a line when
/// the shop is opened, after a sale, and now and then to anyone near, never more than one a minute. His brain walks
/// him about near the spawn point, and stops while someone has his shop open, or he would walk out of their reach.
/// </summary>
public sealed partial class CFShopkeeperServerSystem : EntitySystem
{
    /// <summary>How often the spawn points look for a merchant.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long a shopkeeper lingers after saying goodbye, so the line can be read.</summary>
    private static readonly TimeSpan LeaveDelay = TimeSpan.FromSeconds(2.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private HumanoidProfileSystem _humanoid = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private CFShopSystem _shop = default!;
    [Dependency] private CFShopkeeperSystem _prices = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFGOAPDriverSystem _brain = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;

    private TimeSpan _nextCheck;

    /// <summary>A plain human man, with his own name kept.</summary>
    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFShopkeeperComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextIdle = _timing.CurTime + ent.Comp.LineCooldown;

        if (!TryComp(ent, out HumanoidProfileComponent? humanoid))
            return;

        var look = HumanoidCharacterProfile.Random(
            HumanoidCharacterProfile.RandomizeConfigAll
            & ~HumanoidCharacterProfile.RandomizeCfg.Species
            & ~HumanoidCharacterProfile.RandomizeCfg.Sex
            & ~HumanoidCharacterProfile.RandomizeCfg.Gender
            & ~HumanoidCharacterProfile.RandomizeCfg.Name,
            new HumanoidCharacterProfile()
                .WithSpecies(humanoid.Species)
                .WithSex(Sex.Male)
                .WithGender(Gender.Male)
                .WithName(Name(ent)));

        _visualBody.ApplyProfileTo(ent.Owner, look);
        _humanoid.ApplyProfileTo(ent.Owner, look);
    }

    [SubscribeLocalEvent]
    private void OnOpened(Entity<CFShopkeeperComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, CFShopkeeperUiKey.Key))
            return;

        _brain.Pause(ent.Owner);
        _rotate.TryFaceCoordinates(ent, _transform.GetWorldPosition(args.Actor));
        TrySay(ent, ent.Comp.Greetings);
    }

    /// <summary>Back to strolling once nobody has the shop open.</summary>
    [SubscribeLocalEvent]
    private void OnClosed(Entity<CFShopkeeperComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, CFShopkeeperUiKey.Key) || ent.Comp.LeaveAt != null)
            return;

        if (ent.Comp.Conversations.Count == 0 && !_ui.IsUiOpen(ent.Owner, CFShopkeeperUiKey.Key))
            _brain.Resume(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnBuy(Entity<CFShopkeeperComponent> ent, ref CFShopkeeperBuyMessage args)
    {
        BuyQuoted(ent, args.Actor, args.Lines, args.ShownMarkup);
    }

    public int BuyQuoted(Entity<CFShopkeeperComponent> ent, EntityUid buyer, List<CFShopPurchaseLine> lines, int shownMarkup)
    {
        if (ent.Comp.LeaveAt != null)
            return 0;

        var markup = _prices.MarkupFor(ent, buyer);
        if (markup != shownMarkup)
        {
            _popup.PopupEntity(Loc.GetString("cf-attitude-new-price"), ent, buyer);
            return 0;
        }

        var count = _shop.Buy(buyer, lines, markup);
        if (count > 0)
            TrySay(ent, ent.Comp.Farewells);
        return count;
    }

    /// <summary>A merchant has joined: whoever stands in for them goes at once.</summary>
    [SubscribeLocalEvent]
    private void OnPlayerSpawned(PlayerSpawnCompleteEvent args)
    {
        if (HasComp<CFShopAccessComponent>(args.Mob))
            _nextCheck = TimeSpan.Zero;
    }

    public void Listen(EntityUid target, DoAfterId conversation)
    {
        if (!TryComp(target, out CFShopkeeperComponent? keeper) || keeper.LeaveAt != null)
            return;

        keeper.Conversations.Add(conversation);
        _brain.Pause(target);
        _rotate.TryFaceCoordinates(target, _transform.GetWorldPosition(conversation.Uid));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var deals = EntityQueryEnumerator<CFShopkeeperDealComponent>();
        while (deals.MoveNext(out var buyer, out var deal))
        {
            var before = deal.Offers.Count;
            foreach (var (id, offer) in deal.Offers)
            {
                if (offer.Until <= now || !TryGetEntity(id, out _))
                    deal.Offers.Remove(id);
            }

            if (deal.Offers.Count != before)
                Dirty(buyer, deal);

            if (deal.Offers.Count == 0)
                RemCompDeferred<CFShopkeeperDealComponent>(buyer);
        }

        var keepers = EntityQueryEnumerator<CFShopkeeperComponent>();
        while (keepers.MoveNext(out var uid, out var keeper))
        {
            if (keeper.LeaveAt is { } leaveAt)
            {
                if (now >= leaveAt)
                    Vanish((uid, keeper));
                continue;
            }

            if (keeper.Conversations.Count > 0)
            {
                keeper.Conversations.RemoveAll(id => !_doAfter.IsRunning(id));
                if (keeper.Conversations.Count > 0)
                    continue;

                if (!_ui.IsUiOpen(uid, CFShopkeeperUiKey.Key))
                    _brain.Resume(uid);
            }

            if (now >= keeper.NextIdle && PlayerNear((uid, keeper)))
                TrySay((uid, keeper), keeper.Idle);
        }

        if (now < _nextCheck)
            return;

        // Stations only exist once a round has begun, so nobody is spawned in the lobby.
        _nextCheck = now + CheckInterval;

        var merchantPlaying = MerchantPlaying();
        var spawns = EntityQueryEnumerator<CFShopkeeperSpawnComponent>();
        while (spawns.MoveNext(out var uid, out var spawn))
        {
            Tend((uid, spawn), merchantPlaying, now);
        }
    }

    private void Tend(Entity<CFShopkeeperSpawnComponent> spawn, bool merchantPlaying, TimeSpan now)
    {
        // A merchant spawn point on an adventure site or a map with no station has nobody to serve.
        if (_station.GetOwningStation(spawn) == null)
            return;

        if (spawn.Comp.Current is { } current)
        {
            if (TerminatingOrDeleted(current))
            {
                spawn.Comp.Current = null;
                spawn.Comp.ReturnAt = now + spawn.Comp.ReturnDelay;
            }
            else if (_mobState.IsDead(current) && TryComp(current, out CFShopkeeperComponent? dead))
            {
                Vanish((current, dead));
                spawn.Comp.Current = null;
                spawn.Comp.ReturnAt = now + spawn.Comp.ReturnDelay;
            }
        }

        if (merchantPlaying)
        {
            spawn.Comp.ReturnAt = now + spawn.Comp.ReturnDelay;
            if (spawn.Comp.Current is { } keeper && TryComp(keeper, out CFShopkeeperComponent? comp))
                StartLeaving((keeper, comp));
            return;
        }

        if (spawn.Comp.Current != null || now < spawn.Comp.ReturnAt)
            return;

        var coords = Transform(spawn).Coordinates;
        spawn.Comp.Current = SpawnAtPosition(spawn.Comp.Shopkeeper, coords);

        // The spawn point is his home, whatever happens before his brain first thinks.
        if (TryComp(spawn.Comp.Current, out CFGOAPComponent? brain))
            brain.Home = coords;
        if (TryComp(spawn.Comp.Current, out CFShopkeeperComponent? arrived))
            SpawnAtPosition(arrived.Puff, coords);
    }

    /// <summary>Whether a merchant is in the game: in their body, with a player, and alive.</summary>
    public bool MerchantPlaying()
    {
        var query = EntityQueryEnumerator<CFShopAccessComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out _, out var actor))
        {
            if (actor.PlayerSession.Status == SessionStatus.Disconnected)
                continue;

            if (!_mobState.IsDead(uid))
                return true;
        }

        return false;
    }

    /// <summary>Says goodbye, closes the shop and vanishes a moment later.</summary>
    public void StartLeaving(Entity<CFShopkeeperComponent> ent)
    {
        if (ent.Comp.LeaveAt != null)
            return;

        _ui.CloseUis(ent.Owner);
        _brain.Pause(ent.Owner);
        Say(ent, ent.Comp.Leave);
        ent.Comp.LeaveAt = _timing.CurTime + LeaveDelay;
    }

    private void Vanish(Entity<CFShopkeeperComponent> ent)
    {
        SpawnAtPosition(ent.Comp.Puff, _transform.GetMoverCoordinates(ent));
        QueueDel(ent);
    }

    private bool PlayerNear(Entity<CFShopkeeperComponent> ent)
    {
        foreach (var near in _lookup.GetEntitiesInRange<ActorComponent>(Transform(ent).Coordinates, ent.Comp.IdleRange))
        {
            if (near.Owner != ent.Owner)
                return true;
        }

        return false;
    }

    /// <summary>Says one of the lines, unless a line was said in the last minute.</summary>
    private void TrySay(Entity<CFShopkeeperComponent> ent, List<LocId> lines)
    {
        if (lines.Count == 0 || _timing.CurTime < ent.Comp.NextLine)
            return;

        Say(ent, _random.Pick(lines));
    }

    private void Say(Entity<CFShopkeeperComponent> ent, LocId line)
    {
        var now = _timing.CurTime;
        ent.Comp.NextLine = now + ent.Comp.LineCooldown;
        ent.Comp.NextIdle = ent.Comp.NextLine + _random.Next(ent.Comp.IdleJitter);
        _chat.TrySendInGameICMessage(ent, Loc.GetString(line), InGameICChatType.Speak, ChatTransmitRange.Normal,
            hideLog: true, ignoreActionBlocker: true);
    }
}
