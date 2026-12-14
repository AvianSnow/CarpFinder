namespace Content.Shared.CF.GOAP;

/// <summary>
/// What a brain knows this think, beyond its facts, for its directives to read. Built once a think after the sensors,
/// and only for a creature with directives. Never stored or sent.
/// </summary>
public record struct CFGOAPBlackboard
{
    /// <summary>Its facts this think (<see cref="CFGOAPFact"/>).</summary>
    public ulong Facts;

    /// <summary>Living creatures it could harm within 6 tiles.</summary>
    public int EnemiesNear;

    /// <summary>Living creatures on its side within 6 tiles, itself not counted.</summary>
    public int AlliesNear;

    /// <summary>Enemies near for each of its side there, itself counted: 2 is two to one against it.</summary>
    public float Outnumbered;

    /// <summary>Its own share of Hit Points.</summary>
    public float Health;

    /// <summary>The lowest share of Hit Points among its allies near, 1 with none.</summary>
    public float LowestAllyHealth;

    /// <summary>That ally.</summary>
    public EntityUid? LowestAlly;

    /// <summary>Allies near that are down and dying.</summary>
    public int DyingAllies;

    /// <summary>Whole actions in its pool.</summary>
    public int ActionsLeft;

    /// <summary>Its Multiple Attack Penalty stage: 0, 1 or 2.</summary>
    public int MapStage;

    /// <summary>A spellcaster among the enemies near.</summary>
    public bool CasterSeen;

    /// <summary>How long since it last took a target, while it has one.</summary>
    public TimeSpan SinceFightStart;

    public bool Has(CFGOAPFact fact) => (Facts & (ulong) fact) != 0;
}
