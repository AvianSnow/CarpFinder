using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Surfaces;

/// <summary>On a creature with glue on it. <see cref="CFGlueSystem"/>.</summary>
[RegisterComponent]
public sealed partial class CFGluedComponent : Component
{
    [DataField]
    public TimeSpan Until;
}

/// <summary>
/// Glues the target: slower for a while, and with <see cref="HoldDc"/> held fast for a round as well, unless it Escapes.
/// Anyone beside it can scrape the glue off.
/// </summary>
public sealed partial class CFGlueEffect : CFEffect
{
    [DataField]
    public int SlowFeet = 10;

    [DataField]
    public float DurationSeconds = 60f;

    /// <summary>The DC to Escape being stuck. 0 only slows.</summary>
    [DataField]
    public int HoldDc;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<CFGlueSystem>().Glue(target, SlowFeet, DurationSeconds, HoldDc);
    }
}

/// <summary>Glue on creatures: from a glue bomb, or from standing in what one left.</summary>
public sealed partial class CFGlueSystem : EntitySystem
{
    /// <summary>What it takes to clean it off by hand: the rules' three manipulate actions.</summary>
    private const int ScrapeActions = 3;

    private const string BonusSource = "glue";
    private static readonly EntProtoId Hold = "CFGlueHold";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFActionPoolSystem _pool = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFMonsterShotSystem _holds = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public void Glue(EntityUid target, int slowFeet, float seconds, int holdDc)
    {
        if (!_net.IsServer || !_mobState.IsAlive(target))
            return;

        _bonuses.AddBonus(target, CFBonusStat.Speed, CFBonusType.Status, -slowFeet, seconds, source: BonusSource);
        var glued = EnsureComp<CFGluedComponent>(target);
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (until > glued.Until)
            glued.Until = until;

        if (holdDc > 0)
            _holds.Stick(target, Hold, holdDc);
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFGluedComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!_net.IsServer || !args.CanInteract || !args.CanAccess || _timing.CurTime >= ent.Comp.Until)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("cf-glue-scrape"),
            Act = () => Scrape(user, ent),
        });
    }

    public bool Scrape(EntityUid user, Entity<CFGluedComponent> ent)
    {
        if (!_net.IsServer || TerminatingOrDeleted(ent) || !_mobState.IsAlive(user) || !_pool.TrySpendActions(user, ScrapeActions))
            return false;

        _bonuses.RemoveBonusesFrom(ent, BonusSource);
        if (CompOrNull<CFConditionComponent>(ent)?.Grabber is { } holder && Prototype(holder)?.ID == Hold.Id)
            _conditions.ReleaseGrab(ent);

        _popup.PopupEntity(Loc.GetString("cf-glue-scraped"), ent);
        RemComp(ent, ent.Comp);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFGluedComponent>();
        while (query.MoveNext(out var uid, out var glued))
        {
            if (now >= glued.Until)
                RemCompDeferred(uid, glued);
        }
    }
}
