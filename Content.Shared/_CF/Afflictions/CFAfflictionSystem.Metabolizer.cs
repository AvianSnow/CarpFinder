using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;

namespace Content.Shared.CF.Afflictions;

[RegisterComponent]
public sealed partial class CFContagionMetabolizerComponent : Component
{
    [DataField] public int Rank = 3;
    [DataField] public int Modifier = 11;
}

[RegisterComponent]
public sealed partial class CFMetabolizerDoseComponent : Component
{
    public TimeSpan ImmuneUntil;
    public TimeSpan Due;
    public CFActiveAffliction? Disease;
    public int Rank;
    public int Modifier;
}

public sealed partial class CFMetabolizerEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target && entities.TryGetComponent(args.Source, out CFContagionMetabolizerComponent? item))
            entities.System<CFAfflictionSystem>().Metabolize(target, item);
    }
}

public sealed partial class CFAfflictionSystem
{
    public void Metabolize(EntityUid target, CFContagionMetabolizerComponent item)
    {
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var dose = EnsureComp<CFMetabolizerDoseComponent>(target);
        if (dose.ImmuneUntil > now)
        {
            _popup.PopupEntity(Loc.GetString("cf-metabolizer-immune"), target, target);
            return;
        }

        dose.ImmuneUntil = now + WorldTime(60f);
        dose.Rank = item.Rank;
        dose.Modifier = item.Modifier;
        dose.Disease = null;
        if (HighestLevel(target, null) is not { } selected)
        {
            _popup.PopupEntity(Loc.GetString("cf-affliction-none"), target, target);
            return;
        }

        if (Marker(selected.Proto) == CFConditionKind.Diseased)
        {
            dose.Due = now + WorldTime(10f);
            dose.Disease = selected.Active;
            _popup.PopupEntity(Loc.GetString("cf-metabolizer-wait"), target, target);
            return;
        }

        ResolveDose(target, dose, selected.Active, selected.Proto);
    }

    private void UpdateMetabolizers(TimeSpan now)
    {
        var query = EntityQueryEnumerator<CFMetabolizerDoseComponent>();
        while (query.MoveNext(out var uid, out var dose))
        {
            if (dose.Disease is { } disease && now >= dose.Due)
            {
                dose.Disease = null;
                // Keep the original case. A new infection with the same name is a different target.
                if (TryComp(uid, out CFAfflictionsComponent? comp) && comp.Active.Contains(disease)
                    && _prototypes.Resolve(disease.Id, out var proto))
                    ResolveDose(uid, dose, disease, proto);
            }

            if (now >= dose.ImmuneUntil)
                RemCompDeferred<CFMetabolizerDoseComponent>(uid);
        }
    }

    private void ResolveDose(EntityUid target, CFMetabolizerDoseComponent dose, CFActiveAffliction active, CFAfflictionPrototype proto)
    {
        var cured = CounteractCase(target, active, proto, dose.Rank, dose.Modifier);
        _popup.PopupEntity(Loc.GetString(cured ? "cf-affliction-cured" : "cf-affliction-unchanged"), target, target);
    }
}
