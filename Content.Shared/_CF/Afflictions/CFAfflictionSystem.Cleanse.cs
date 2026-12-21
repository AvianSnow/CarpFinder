using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Robust.Shared.Random;

namespace Content.Shared.CF.Afflictions;

public sealed partial class CFCleanseAfflictionEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is not { } target)
            return;

        var marker = args.Mode switch
        {
            2 => CFConditionKind.Diseased,
            3 => CFConditionKind.Cursed,
            _ => CFConditionKind.Poisoned,
        };
        entities.System<CFAfflictionSystem>().Cleanse(args.User, target, marker, args.Rank, args.Dc - 10);
    }
}

public sealed partial class CFAfflictionSystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>A spell can ease the same infection once and try to counteract on every heightened cast.</summary>
    public void Cleanse(EntityUid caster, EntityUid target, CFConditionKind marker, int rank, int modifier)
    {
        if (!_net.IsServer)
            return;

        if (HighestLevel(target, marker) is not { } selected)
        {
            _popup.PopupEntity(Loc.GetString("cf-affliction-none"), target, caster);
            return;
        }

        var (active, proto) = selected;
        var eased = active.Stage > 1 && !active.CleansedStage;
        if (eased)
        {
            // Keep the original next save. A spell does not cause a fresh dose of stage damage.
            active.Stage--;
            active.CleansedStage = true;
            RefreshMarkers(target, Comp<CFAfflictionsComponent>(target));
        }

        var requiredRank = marker == CFConditionKind.Cursed ? 4 : 3;
        var cured = rank >= requiredRank && CounteractCase(target, active, proto, rank, modifier);
        var message = cured ? "cf-affliction-cured" : eased ? "cf-affliction-eased" : "cf-affliction-unchanged";
        _popup.PopupEntity(Loc.GetString(message), target, caster);
        if (caster != target)
            _popup.PopupEntity(Loc.GetString(message), target, target);
    }

    /// <summary>Pick the highest level, then the worst active stage. Without a type, consider disease and poison only.</summary>
    private (CFActiveAffliction Active, CFAfflictionPrototype Proto)? HighestLevel(EntityUid target, CFConditionKind? marker)
    {
        if (!TryComp(target, out CFAfflictionsComponent? comp))
            return null;

        (CFActiveAffliction Active, CFAfflictionPrototype Proto)? best = null;
        foreach (var active in comp.Active)
        {
            if (!_prototypes.Resolve(active.Id, out var proto) || Marker(proto) is not { } kind)
                continue;
            if (marker == null ? kind == CFConditionKind.Cursed : marker != kind)
                continue;
            if (best is not { } current || proto.Level > current.Proto.Level
                || proto.Level == current.Proto.Level && active.Stage > current.Active.Stage)
                best = (active, proto);
        }

        return best;
    }

    private bool CounteractCase(EntityUid target, CFActiveAffliction active, CFAfflictionPrototype proto, int rank, int modifier)
    {
        var degree = CFDegrees.DegreeOfSuccess(_random.Next(1, 21), modifier, Math.Max(proto.Dc, active.InfusedDc));
        return CFCounteractSystem.Counteracts(degree, rank, proto.CounteractRank)
               && Marker(proto) is { } marker && Cure(target, marker, active) > 0;
    }
}
