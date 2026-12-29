using Content.Shared.CF.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared.CF.Items;

/// <summary>
/// On a Wand of Shardstorm's spell: once it is cast, one more bolt flies at the nearest enemy every 6 seconds for a minute,
/// for as long as the wand is held.
/// </summary>
[RegisterComponent]
public sealed partial class CFShardstormSpellComponent : Component;

/// <summary>On a creature whose Wand of Shardstorm keeps firing.</summary>
[RegisterComponent]
public sealed partial class CFShardstormComponent : Component
{
    [ViewVariables]
    public EntityUid Action;

    [ViewVariables]
    public EntityUid Wand;

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>
/// The limelight of a Wand of Legerdemain is on this creature. It cannot be concealed, and those it caught stay fascinated
/// until the light goes out: after a minute, or when the creature hides or turns invisible.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFLimelightComponent : Component
{
    [ViewVariables]
    public EntityUid Glow;

    [ViewVariables]
    public List<EntityUid> Audience = new();

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public TimeSpan Until;
}

public enum CFWandFollowUp : byte
{
    /// <summary>Right after a cast from the wand.</summary>
    AfterCast,

    /// <summary>While its holder has the temporary Hit Points the wand's spell gave.</summary>
    WhileGhosts,
}

/// <summary>On an action of a wand that only works after its spell.</summary>
[RegisterComponent]
public sealed partial class CFWandFollowUpComponent : Component
{
    [DataField(required: true)]
    public CFWandFollowUp Needs;
}

/// <summary>Raised on the user of a wand's own action, for the server to carry out.</summary>
[ByRefEvent]
public readonly record struct CFWandTrickEvent(EntityUid User, EntityUid Action, EntityUid? Target, EntityCoordinates? Position, CFEffect Effect, int Dc, int Rank);

/// <summary>An effect the server's <c>CFWandEffectSystem</c> carries out.</summary>
public abstract partial class CFWandTrickEffect : CFEffect
{
    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        var trick = new CFWandTrickEvent(args.User, args.Source, args.Target, args.Position, this, args.Dc, args.Rank);
        entities.EventBus.RaiseEvent(EventSource.Local, ref trick);
    }
}

/// <summary>Turns a limelight on the user: enemies within 30 feet that fail a Will save are fascinated.</summary>
public sealed partial class CFLimelightEffect : CFWandTrickEffect
{
    [DataField]
    public int Feet = 30;
}

/// <summary>Ends the user's temporary Hit Points from the wand, and the target's frightened 1 becomes 2 (Teeming Ghosts).</summary>
public sealed partial class CFLooseGhostsEffect : CFWandTrickEffect;

/// <summary>Fills a burst round the aimed point with magical darkness.</summary>
public sealed partial class CFDarknessEffect : CFWandTrickEffect
{
    [DataField]
    public int Feet = 20;

    /// <summary>Above 0, enemies in it save against fear every 6 seconds, at this DC (Hopeless Night).</summary>
    [DataField]
    public int FearDc;
}

/// <summary>Where a Wand of Hopeless Night's darkness is, and whose it is.</summary>
[RegisterComponent]
public sealed partial class CFHopelessNightComponent : Component
{
    [ViewVariables]
    public EntityUid User;

    [ViewVariables]
    public int Dc;

    [ViewVariables]
    public float Radius;

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public TimeSpan Until;
}
