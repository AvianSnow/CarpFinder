using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Character;
using Content.Shared.CF.Character.Grants;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.Examine;
using Content.Shared.Item;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.CF.Actions;

public sealed partial class CFSpriteSleepSystem : EntitySystem
{
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFCharmedSleepSystem _disguise = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnSleep(Entity<CFCharacterFeaturesComponent> ent, ref SleepStateChangedEvent args)
    {
        if (args.FellAsleep)
            Sleep(ent, false);
        else if (TryComp(ent, out CFCharmedObjectComponent? charm) && !MagicSleep(ent, charm))
            Wake(ent, charm);
    }

    [SubscribeLocalEvent]
    private void OnMagicSleep(Entity<CFCharacterFeaturesComponent> ent, ref CFPutToSleepEvent args)
    {
        Sleep(ent, true);
    }

    private void Sleep(EntityUid uid, bool magic)
    {
        if (!_features.HasDream(uid, CFSpriteDream.CharmedSleep))
            return;

        if (TryComp(uid, out CFCharmedObjectComponent? previous))
        {
            previous.MagicSleep |= magic;
            return;
        }

        var charm = EnsureComp<CFCharmedObjectComponent>(uid);
        charm.MagicSleep = magic;
        charm.OriginalName = Name(uid);
        charm.OriginalDescription = MetaData(uid).EntityDescription;
        _meta.SetEntityName(uid, Loc.GetString("cf-sprite-coin"));
        _meta.SetEntityDescription(uid, Loc.GetString("cf-sprite-coin-desc"));
        if (TryComp(uid, out ItemComponent? item))
            charm.OriginalSize = item.Size.Id;
        _items.SetSize(uid, "Tiny", EnsureComp<ItemComponent>(uid));
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<CFCharmedObjectComponent> ent, ref ExaminedEvent args)
    {
        if (!_disguise.Fooled(ent, ent.Comp, args.Examiner))
            args.PushText(Loc.GetString("cf-sprite-recognized", ("name", ent.Comp.OriginalName)));
    }

    private bool MagicSleep(EntityUid uid, CFCharmedObjectComponent charm)
    {
        return charm.MagicSleep && CompOrNull<CFConditionComponent>(uid)?.KnockedOutUntil > _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<CFCharmedObjectComponent>();
        while (query.MoveNext(out var uid, out var charm))
        {
            if (!_features.HasDream(uid, CFSpriteDream.CharmedSleep) ||
                !HasComp<SleepingComponent>(uid) && !MagicSleep(uid, charm))
                Wake(uid, charm);
        }
    }

    private void Wake(EntityUid uid, CFCharmedObjectComponent charm)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (_containers.TryGetContainingContainer((uid, null, null), out var container))
            _containers.Remove(uid, container, force: true);
        if (charm.OriginalSize is { } size)
            _items.SetSize(uid, size);
        else
            RemComp<ItemComponent>(uid);
        _meta.SetEntityName(uid, charm.OriginalName);
        _meta.SetEntityDescription(uid, charm.OriginalDescription);
        RemComp<CFCharmedObjectComponent>(uid);
    }
}
