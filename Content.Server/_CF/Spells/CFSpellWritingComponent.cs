using Content.Shared.CF.Character;
using Content.Shared.CF.Languages;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Spells;

/// <summary>A worn spell page that can be read independently by each character.</summary>
[RegisterComponent]
public sealed partial class CFSpellWritingComponent : Component
{
    [DataField(required: true)] public ProtoId<CFSpellPrototype> Spell;
    [DataField(required: true)] public LocId Misreading;
    [DataField] public ProtoId<CFLanguagePrototype> Language = "Common";

    /// <summary>Only explicitly sacred texts qualify, even if a spell is on the divine list.</summary>
    [DataField] public CFReligiousWriting? Faith;

    public readonly HashSet<EntityUid> Readers = new();
    public readonly HashSet<EntityUid> Failed = new();
}

[DataDefinition]
public sealed partial class CFReligiousWriting
{
    [DataField(required: true)] public ProtoId<CFDeityPrototype> Deity;
    [DataField(required: true)] public LocId Tenet;
    [DataField(required: true)] public LocId FalseTenet;
}
