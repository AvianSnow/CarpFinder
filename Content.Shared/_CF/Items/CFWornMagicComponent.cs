using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Terrain;
using Content.Shared.CF.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Items;

/// <summary>
/// What a magic item does for whoever wears it: bonuses, resistances, Hit Points, terrain it makes easy, and actions.
/// Everything starts as it goes on in one of the slots its <c>Clothing</c> names (never a pocket) and ends as it comes
/// off. <c>CFWornMagicSystem</c> on the server does the work.
/// </summary>
[RegisterComponent]
public sealed partial class CFWornMagicComponent : Component
{
    /// <summary>It works while held in a hand instead of worn, as an instrument does.</summary>
    [DataField]
    public bool Held;

    /// <summary>It works both in a hand and in one of its slots, as a rune on a clan dagger does.</summary>
    [DataField]
    public bool Carried;

    [DataField]
    public List<CFWornBonus> Bonuses = new();

    [DataField]
    public List<CFActiveResistance> Resistances = new();

    /// <summary>Added to the maximum and to the current Hit Points while worn. Both go down again as it comes off.</summary>
    [DataField]
    public int HitPoints;

    /// <summary>Difficult terrain of these causes is ignored while it is worn.</summary>
    [DataField]
    public List<CFTerrainCause> IgnoresTerrain = new();

    /// <summary>Hit Points given back every minute.</summary>
    [DataField]
    public int HealPerMinute;

    /// <summary>The wearer never gets hungry or thirsty.</summary>
    [DataField]
    public bool Sustains;

    /// <summary>
    /// Actions the wearer has meanwhile, a cantrip's spell action included. Their cooldowns and daily uses stay with the item.
    /// </summary>
    [DataField]
    public List<EntProtoId> Actions = new();

    /// <summary>
    /// Reactions the wearer has meanwhile. They are in the order on the Reactions tab, and what is left of their daily uses
    /// and waits stays with the item.
    /// </summary>
    [DataField]
    public List<CFReaction> Reactions = new();

    /// <summary>Components the wearer has meanwhile, such as <see cref="CFLentLowLightComponent"/>.</summary>
    [DataField]
    public ComponentRegistry WearerHas = new();

    /// <summary>Those of <see cref="WearerHas"/> the wearer did not have before, to be taken away again.</summary>
    [ViewVariables]
    public HashSet<string> Lending = new();

    /// <summary>The wearer can breathe under water.</summary>
    [DataField]
    public bool WaterBreathing;

    /// <summary>The wearer walks on water.</summary>
    [DataField]
    public bool WaterWalking;

    /// <summary>The wearer swims as fast as they walk.</summary>
    [DataField]
    public bool SwimsAsLand;

    /// <summary>The wearer can Step in difficult terrain.</summary>
    [DataField]
    public bool FeatherStep;

    /// <summary>An item bonus to Athletics checks to Swim.</summary>
    [DataField]
    public int SwimBonus;

    /// <summary>The bonuses only count without armor, as for bands that are armor themselves.</summary>
    [DataField]
    public bool Unarmored;

    /// <summary>The bonuses are on the wearer now.</summary>
    [ViewVariables]
    public bool BonusesOn;

    /// <summary><see cref="Reactions"/> as they are lent, kept here with what has been used of them.</summary>
    [ViewVariables]
    public List<CFKnownReaction> Lent = new();

    /// <summary>The action entities, in the order of <see cref="Actions"/>.</summary>
    [ViewVariables]
    public List<EntityUid?> ActionEntities = new();

    /// <summary>Who it works for right now.</summary>
    [ViewVariables]
    public EntityUid? Wearer;

    /// <summary>How many Hit Points it gave its wearer, to be taken back.</summary>
    [ViewVariables]
    public int GivenHitPoints;

    [ViewVariables]
    public TimeSpan NextMinute;

    /// <summary>The worn magic item an action comes from, which keeps the action in a container of its own.</summary>
    public static EntityUid? ItemOf(IEntityManager entities, EntityUid action)
    {
        var parent = entities.GetComponent<TransformComponent>(action).ParentUid;
        return entities.HasComponent<CFWornMagicComponent>(parent) ? parent : null;
    }

    /// <summary>Whether something begun with a worn item may go on: it is still worn, or no item was behind it. Server only.</summary>
    public static bool StillWorn(IEntityManager entities, EntityUid? item, EntityUid wearer)
    {
        return item is not { } uid || entities.TryGetComponent(uid, out CFWornMagicComponent? magic) && magic.Wearer == wearer;
    }
}

/// <summary>One bonus of a worn magic item. Two item bonuses to the same thing do not add up: the higher counts.</summary>
[DataDefinition]
public sealed partial class CFWornBonus
{
    [DataField(required: true)]
    public CFBonusStat Stat;

    [DataField]
    public CFBonusType Type = CFBonusType.Item;

    [DataField(required: true)]
    public int Value;

    /// <summary>With <see cref="CFBonusStat.SkillChecks"/>, the only skill it counts for.</summary>
    [DataField]
    public ProtoId<CFAbilitySkillPrototype>? Skill;

    /// <summary>It only counts against something with this trait.</summary>
    [DataField]
    public ProtoId<CFTraitPrototype>? Trait;
}
