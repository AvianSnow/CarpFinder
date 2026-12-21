using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared.CF.GOAP;

/// <summary>
/// How a creature fights. A personality says when it runs and how it moves. This says who it goes for and what it
/// thinks an action is worth, so a cowardly beast and a cowardly tactician are different. Set <c>parent</c> to start
/// from another set and change only what differs.
/// </summary>
[Prototype("goapTactics")]
public sealed partial class CFGOAPTacticsPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<CFGOAPTacticsPrototype>))]
    public string[]? Parents { get; private set; }

    [AbstractDataField]
    public bool Abstract { get; private set; }

    // Who it goes for. Each of these adds to a target's score, and the highest score wins.

    /// <summary>Score lost per tile of walking.</summary>
    [DataField]
    public float Distance = 0.1f;

    /// <summary>Score at no hit points, scaled down to nothing at full.</summary>
    [DataField]
    public float Wounded = 0.5f;

    /// <summary>Score for a target one plain hit could drop.</summary>
    [DataField]
    public float Finish = 1f;

    /// <summary>Score for whoever hurt it last.</summary>
    [DataField]
    public float Payback = 0.5f;

    /// <summary>Score for the target it already has, so it does not keep changing its mind.</summary>
    [DataField]
    public float Commitment = 0.5f;

    /// <summary>
    /// Response curves added to a target's score, after the weights above, which keep their meaning. Each takes one
    /// thing it can tell about the target (<see cref="CFGOAPInput"/>), from 0 to 1.
    /// </summary>
    [DataField]
    public List<CFGOAPConsideration> Considerations = new();

    /// <summary>Score for a creature that casts spells.</summary>
    [DataField]
    public float Casters;

    /// <summary>Score for a companion. Below zero, it would rather go for the one giving the orders.</summary>
    [DataField]
    public float Companions = -0.3f;

    /// <summary>
    /// How well it sizes a target up, from 0 to 1. At 0 it assumes every fight is an even one, as a beast does. At 1 it
    /// reads armor and stance as well as a veteran. Left unset, a creature with an intelligence that reads Wisdom
    /// takes it from its Wisdom, and anyone else from <see cref="DefaultInsight"/>.
    /// </summary>
    [DataField]
    public float? Insight;

    /// <summary>The insight of tactics that leave it unset, for a creature whose intelligence does not read Wisdom.</summary>
    public const float DefaultInsight = 0.5f;

    // What an action is worth. Every one is measured against a clean Strike, which is worth 1.

    /// <summary>Scales what a Strike is worth.</summary>
    [DataField]
    public float Strike = 1f;

    /// <summary>Scales what Demoralize is worth. 0 never tries it.</summary>
    [DataField]
    public float Frighten = 1f;

    /// <summary>Scales what Feint is worth. 0 never tries it.</summary>
    [DataField]
    public float Feint = 1f;

    /// <summary>
    /// It will not make a Strike worth less than this share of a clean one. Swinging all the time keeps the pool from
    /// filling, and only a full pool clears Multiple Attack Penalty, so this is what makes it stop and wait.
    /// 0 swings regardless.
    /// </summary>
    [DataField]
    public float Discipline = 0.25f;

    /// <summary>
    /// Fights in turns: it waits for a full pool, then spends it in one burst planned as a whole (Strikes, a Feint
    /// before them, the shield up after). In place of Strike, HoldBack, Demoralize and Feint one at a time.
    /// </summary>
    [DataField]
    public bool TurnChaining;

    /// <summary>
    /// What healing is worth, where a clean Strike is 1: this times how badly the creature needs it, by the share of
    /// its Hit Points it is missing. 0 never heals anyone else.
    /// </summary>
    [DataField]
    public float Heal = 1.5f;

    /// <summary>What bringing a dying friend back is worth, with Heal or Stabilize.</summary>
    [DataField]
    public float Rescue = 4f;

    /// <summary>What a bonus such as Bless is worth on each friend it reaches, in a fight.</summary>
    [DataField]
    public float Buff = 0.3f;

    /// <summary>What a spell slot costs to spend, for each rank of the slot. A cantrip costs nothing.</summary>
    [DataField]
    public float SlotCost = 0.3f;

    /// <summary>
    /// What a spell for its friends has to be worth per action before it stops fighting to help them (the AidAlly goal).
    /// </summary>
    [DataField]
    public float AidAt = 0.4f;

    /// <summary>What a Focus Point costs to spend.</summary>
    [DataField]
    public float FocusCost = 0.2f;

    /// <summary>What raising a shield at the end of a turn is worth, where a clean Strike is 1.</summary>
    [DataField]
    public float TurnShield = 0.3f;

    /// <summary>What stepping out of a foe's reach first is worth, where a clean Strike is 1. 0 never steps.</summary>
    [DataField]
    public float TurnStep;

    /// <summary>
    /// What walking to cover before it shoots is worth, for greater cover from none; less cover is worth a share. 0
    /// never walks to cover. Also sets the value of spending the last action to Take Cover after firing.
    /// </summary>
    [DataField]
    public float TurnCover;

    /// <summary>Actions of its own a creature that fights in turns may use in one, as the owlbear's Screech.</summary>
    [DataField]
    public List<CFGOAPTurnAbility> TurnAbilities = new();
}

/// <summary>
/// An action the creature has, offered once a turn while enough foes are near: an instant action, such as a screech
/// around it, used through the action a player would click.
/// </summary>
[DataDefinition]
public sealed partial class CFGOAPTurnAbility
{
    /// <summary>The action's prototype. The creature must have one of it, from <c>ActionGrant</c> or a grant.</summary>
    [DataField(required: true)]
    public EntProtoId Action;

    /// <summary>What using it is worth, where a clean Strike is 1.</summary>
    [DataField]
    public float Worth = 1f;

    /// <summary>How many living creatures it could harm must be within <see cref="WithinTiles"/>.</summary>
    [DataField]
    public int MinFoes = 1;

    [DataField]
    public float WithinTiles = 2f;
}
