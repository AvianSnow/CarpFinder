using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

[RegisterComponent]
public sealed partial class CFLanternAdeptComponent : Component { }

/// <summary>Light reveals a creature while it is in range. Its underlying Hide and invisibility timers keep running.</summary>
public sealed partial class CFLanternSystem : EntitySystem
{
    public const int AdeptFeet = 30;
    private const float AdeptRadius = AdeptFeet / CFMelee.FeetPerTile;
    private const float NormalRadius = 20f / CFMelee.FeetPerTile;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFImplementSystem _implements = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public void Upgrade(EntityUid owner)
    {
        EnsureComp<CFLanternAdeptComponent>(owner);
        foreach (var item in _hands.EnumerateHeld(owner))
        {
            if (CompOrNull<CFImplementComponent>(item)?.Kind == CFImplementKind.Lantern)
                _lights.SetRadius(item, AdeptRadius);
        }
    }

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFImplementComponent> ent, ref GotEquippedHandEvent args)
    {
        if (_net.IsServer && ent.Comp.Kind == CFImplementKind.Lantern && HasComp<CFLanternAdeptComponent>(args.User))
            _lights.SetRadius(ent, AdeptRadius);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFImplementComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (_net.IsServer && ent.Comp.Kind == CFImplementKind.Lantern && !TerminatingOrDeleted(ent))
            _lights.SetRadius(ent, NormalRadius);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFStealthComponent, CFConditionComponent>();
        while (query.MoveNext(out var uid, out var stealth, out var conditions))
        {
            var invisible = conditions.Concealed && conditions.FlatCheckDc >= CFConditionSystem.HiddenFlatCheck;
            if (!invisible && !stealth.LanternLit || invisible && stealth.NextLightCheck > now)
                continue;

            stealth.NextLightCheck = now + TimeSpan.FromSeconds(0.2);
            var lit = invisible && InLight(uid);
            if (lit == stealth.LanternLit)
                continue;

            stealth.LanternLit = lit;
            Dirty(uid, stealth);
        }
    }

    private bool InLight(EntityUid target)
    {
        var query = EntityQueryEnumerator<CFLanternAdeptComponent>();
        while (query.MoveNext(out var owner, out _))
        {
            if (_mobs.IsAlive(owner) && _implements.IsHolding(owner, CFImplementKind.Lantern)
                && (owner == target || _interaction.InRangeUnobstructed(owner, target, AdeptRadius)))
                return true;
        }

        return false;
    }
}
