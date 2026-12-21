using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>
/// An archetype: a set of feats a character of another class can take, starting with its dedication. Its feats are
/// <c>cfFeat</c> prototypes that name it in <see cref="CFFeatPrototype.Archetype"/>. With the Free Archetype variant
/// (<c>cf.free_archetype</c>) every character has a slot for one at levels 2 and 4.
/// </summary>
[Prototype("archetype")]
public sealed partial class CFArchetypePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>The feat that has to be taken first.</summary>
    [DataField(required: true)]
    public ProtoId<CFFeatPrototype> Dedication;

    /// <summary>Set on a multiclass archetype. A character of this class cannot take it.</summary>
    [DataField]
    public ProtoId<CFClassPrototype>? Class;
}

/// <summary>
/// What an archetype feat slot may hold. A build comes from a client, so the builder, the Level Up tab and the server
/// all ask here.
/// </summary>
public static class CFArchetypes
{
    public const string DedicationTrait = "Dedication";

    /// <summary>The levels with a Free Archetype slot, up to the level cap.</summary>
    public static readonly int[] SlotLevels = { 2, 4, 6, 8, 10 };

    /// <summary>Whether the Free Archetype variant is on.</summary>
    public static bool FreeArchetype()
    {
        return IoCManager.Resolve<IConfigurationManager>().GetCVar(CFCVars.FreeArchetype);
    }

    /// <summary>The feat in the archetype slot of a level, or null.</summary>
    public static ProtoId<CFFeatPrototype>? Slot(CFCharacterBuildData build, int level)
    {
        return level switch
        {
            2 => build.ArchetypeFeatLevel2,
            4 => build.ArchetypeFeatLevel4,
            6 or 8 or 10 when CFLevelUp.Pick(build, CFLevelSlot.ArchetypeFeat, level) is { } id =>
                new ProtoId<CFFeatPrototype>(id),
            _ => null,
        };
    }

    /// <summary>
    /// Whether this feat can go in the archetype slot of <paramref name="level"/>. A new dedication needs
    /// two additional feats from the previous archetype. Other feats require an earlier dedication.
    /// </summary>
    public static bool Fits(IPrototypeManager prototypes, CFCharacterBuildData build, CFFeatPrototype feat, int level)
    {
        if (feat.Archetype is not { } archetypeId
            || feat.Level > level
            || !prototypes.TryIndex(archetypeId, out CFArchetypePrototype? archetype))
        {
            return false;
        }

        // A class cannot multiclass into itself.
        if (archetype.Class != null && archetype.Class == build.Class)
            return false;

        foreach (var other in SlotLevels)
        {
            if (other == level || Slot(build, other) is not { } taken)
                continue;

            if (taken.Id == feat.ID)
                return false;
        }

        if (feat.Traits.Contains(DedicationTrait))
        {
            ProtoId<CFArchetypePrototype>? previous = null;
            var followUps = 0;
            foreach (var other in SlotLevels)
            {
                if (other >= level || Slot(build, other) is not { } taken
                    || !prototypes.TryIndex(taken, out CFFeatPrototype? held))
                    continue;

                if (held.Traits.Contains(DedicationTrait))
                {
                    previous = held.Archetype;
                    followUps = 0;
                }
                else if (previous == held.Archetype)
                    followUps++;
            }

            return previous == null || followUps >= 2;
        }

        foreach (var other in SlotLevels)
        {
            if (other < level && Slot(build, other) is { } taken && taken == archetype.Dedication)
                return true;
        }

        return false;
    }
}
