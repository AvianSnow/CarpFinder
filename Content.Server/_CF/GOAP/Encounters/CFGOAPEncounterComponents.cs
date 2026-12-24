using Content.Server.CF.GOAP.Steering;
using Content.Shared.DeviceLinking;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Encounters;

/// <summary>
/// Spawns an encounter when a player's character comes near, and stays as the group's shared memory.
/// Everything a DM needs is plain text or a number, because VV cannot add to a list.
/// </summary>
[RegisterComponent]
public sealed partial class CFGOAPEncounterSpawnerComponent : Component
{
    public static readonly ProtoId<SourcePortPrototype> DiedPort = "CFEncounterMemberDied";
    public static readonly ProtoId<SourcePortPrototype> RoutedPort = "CFEncounterRouted";
    public static readonly ProtoId<SourcePortPrototype> ClearedPort = "CFEncounterCleared";

    /// <summary>The <c>encounter</c> prototype to use.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public string Encounter = "SmallGroup";

    /// <summary>Entity ids, separated by commas. Replaces the encounter's mobs when filled in.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public string Mobs = string.Empty;

    /// <summary>
    /// How many to spawn, going round <see cref="Mobs"/> in order. 0 spawns one of each mob typed in <see cref="Mobs"/>,
    /// or the encounter's count when that is empty. <c>mobs: CFMobWolf</c> with <c>amount: 2</c> is two wolves.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int Amount;

    /// <summary>How near a player has to come.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float TriggerFeet = 90f;

    /// <summary>Makes everything it spawns elite or weak (Monster Core's adjustments).</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public Content.Shared.CF.Combat.CFAdjustmentKind Adjustment;

    /// <summary>
    /// Monster templates every member gets as it spawns (<c>monsterTemplate</c> ids, separated by commas, since VV cannot
    /// add to a list): "Zombie, Elite". An id that is no template, or one that does not fit, is skipped.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public string Templates = string.Empty;

    /// <summary>
    /// It spawns as soon as the map runs, without waiting for a player to come near. For a group that has a life of
    /// its own, such as a tribe.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public bool Immediate;

    /// <summary>Whether it is waiting to spawn. It turns off after spawning. Turn it back on to spawn again.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public bool Armed = true;

    /// <summary>The living members, in the order they take flanking slots.</summary>
    [ViewVariables]
    public List<EntityUid> Members = new();

    /// <summary>How many it spawned.</summary>
    [ViewVariables]
    public int Total;

    [ViewVariables]
    public float RoutAt;

    /// <summary>Whether the group has broken and is running.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool Routed;

    /// <summary>The creature the whole group is after.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>Which way around the target the flanking slots start, in radians.</summary>
    public float FlankAngle;

    /// <summary>The arrows the first member builds and the whole group reads.</summary>
    public CFGOAPFlowField Field = new();

    public TimeSpan NextCheck;
}

/// <summary>Ties a creature to the spawner that holds its group.</summary>
[RegisterComponent]
public sealed partial class CFGOAPEncounterMemberComponent : Component
{
    [ViewVariables]
    public EntityUid Group;
}

/// <summary>The leader of its group. A player in this body orders the rest by pointing. See <c>CFGOAPCommandSystem</c>.</summary>
[RegisterComponent]
public sealed partial class CFGOAPCommanderComponent : Component
{
}

/// <summary>Where a group stands around its target.</summary>
public static class CFGOAPFlankSlots
{
    /// <summary>
    /// Members pair up on opposite sides, because flanking needs a line through the target.
    /// The first two take one axis, the next two the axis across it.
    /// </summary>
    public static float Angle(int index, float baseAngle)
    {
        return baseAngle + index / 2 * MathF.PI / 2f + index % 2 * MathF.PI;
    }
}
