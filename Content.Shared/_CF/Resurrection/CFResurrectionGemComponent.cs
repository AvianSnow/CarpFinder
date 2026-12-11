using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Resurrection;

/// <summary>
/// A Resurrection Gem: the Resurrect ritual in an item. Held, it is used on a dead player character. Worn on the neck,
/// it rolls for its wearer the moment before death. One roll, with the best of Religion, Medicine and Society the
/// roller is trained in. The rules are in <c>CFResurrectionSystem</c> on the server.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFResurrectionGemComponent : Component
{
    /// <summary>The DC of the check. Flat and easy, the user's choice on 11 December 2026: the ritual's own is 26 or more.</summary>
    [DataField]
    public int Dc = 12;

    /// <summary>How long the ritual over a body takes, where the rules take a day.</summary>
    [DataField]
    public float RitualSeconds = 12f;

    /// <summary>How long a ghost has to say whether it wants to come back.</summary>
    [DataField]
    public float AnswerSeconds = 30f;

    /// <summary>The next d20, for tests. 0 rolls.</summary>
    [DataField]
    public int NextRoll;

    /// <summary>Who is waiting on a ghost's answer, and for whom. Null when nobody is.</summary>
    [ViewVariables]
    public EntityUid? PendingUser;

    [ViewVariables]
    public EntityUid? PendingTarget;

    [ViewVariables]
    public TimeSpan PendingUntil;
}

/// <summary>
/// On a creature raised with a plain success: clumsy 1, drained 1 and enfeebled 1 that nothing ends but a long rest,
/// where the rules say a week.
/// </summary>
[RegisterComponent]
public sealed partial class CFResurrectionSicknessComponent : Component;

[Serializable, NetSerializable]
public sealed partial class CFResurrectDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Asks the server to conjure an item for <paramref name="User"/> at a price, as the Resurrect spell does its gem. The
/// effect is in Shared and coins are on the server, so it goes by event.
/// </summary>
[ByRefEvent]
public record struct CFConjureItemRequestEvent(EntityUid User, EntProtoId Prototype, int Copper, int MinLevel);
