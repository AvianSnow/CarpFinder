namespace Content.Shared.CF.Effects;

/// <summary>
/// A gust of wind around the user (Wing-Beat Gust): small flames within <see cref="Feet"/> go out, burning creatures
/// stop burning, and gas and smoke there blow away. A fire in a hearth or a brazier is too big for it. The server's
/// <c>CFGustSystem</c> does the work, because stock fire is server-side.
/// </summary>
public sealed partial class CFGustEffect : CFEffect
{
    [DataField]
    public int Feet = 5;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var ev = new CFGustEvent(Feet);
        entities.EventBus.RaiseLocalEvent(args.User, ref ev);
    }
}

/// <summary>Raised on the creature that made a gust. See <see cref="CFGustEffect"/>.</summary>
[ByRefEvent]
public record struct CFGustEvent(int Feet);
